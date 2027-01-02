# Deferred work

<a id="conveyor-treads-and-arrow"></a>
### The Conveyor's moving treads and direction arrow

- **source:** the capability probe of [conveyor-dimensions](spec-conveyor-dimensions.md), 1 January 2027; residual R3 of [CAT-019](../../docs/planning/elements/CAT-019-conveyor.md#8-delivery-and-residuals).
- **summary:** the belt's face is plain, so a player sees that it runs only from its wheels and rollers, and not which way it carries. Treads that stand still would say the wrong thing about a running belt, so none are drawn until they can move (coordinator, 1 January 2027).
- **what the mapping must do:** take the committed travel of a named coordinate times a scale that may be a setting (`surface_per_radian`), and wrap it into one tread pitch, so that a tread that leaves one end comes back at the other. The value shown between two committed ticks must not run backwards across the wrap. A second output is the sign of the speed, for the arrow. How many treads are drawn follows `length`; their size and spacing do not.
- **evidence:** the mappings are `Identity`, `SineCyclesToUnit`, `StateValues` and `ClampToEndpoints`; none wraps.
- **files:** `schemas/workshop_wire.fbs` (`PresentationValueMapping`), `CuriousContraptions.Abstractions/ElementPresentation.cs`, the bundle's validation, the animation evaluator and its worker, the wire codec; then `conveyor.tscn` and the Conveyor's declaration.
- **other users:** every drawn drive belt and chain, whose links move the same way along their route.
- **also in this slice, the look of a drive belt between wheels that stand far apart sideways:** in the angled view the belt from a Motor to a 10 by 4 m Conveyor looks crossed, like a figure eight. Its way does not cross and the Conveyor turns the right way (review of conveyor-dimensions, 1 January 2027): `Connector` in `engine/gpu/MechanicalLinkPresentation.cs` (called by `Route`) bends each strand, and the bends overlap when they are seen at an angle. Straight strands between the same points did not cross at any size or angle the reviewer tried.
- **likely home:** `ENGINE-CAPABILITY-INSTANCES` (wrap mapping), then a small data slice for the Conveyor.
- **owner:** the coordinator.
- **status:** open.

<a id="rope-wheel-side"></a>
- source_spec: `_bmad-output/implementation-artifacts/spec-rope-creep.md`
  summary: **Next in line, directly after ENGINE-ROPE-CREEP, design first.** The way of a rope jumps when an eye lies in front of a wheel near its axis, because `RopeGeometry.ChooseWinding` takes the side of the wheel anew from the eye's place in the wheel's plane. A rope there can pull or fall slack by that jump.
  evidence: With the Weight standing still and its eye near the axis, the measured way changed between 4.38 and 5.50 m, 1.1 m (native probe). It concerns eyes within the wheel's radius of 0.4 m of the axis. By the formula, a side that is kept still leaves a jump of up to 1.26 m when the eye crosses the axis, so keeping the side is no repair.
  destination: a slice of its own. Thought to start from (coordinator, 30 December 2026): seen in space a rope leaves the rim in the tangent plane of each leg; a sideways guide by the cheeks of the groove, or a way over the rim that is continuous in the eye's place, is worth more than keeping the side. The slice also draws the rope along the way that is solved, tangent, arc, tangent, so that a player sees why it is as long as it is; today the page draws each leg straight to the mark on the wheel. The drawing takes its points from the same route function, and nothing is measured twice. The contract is [spec-rope-wheel-plane.md](spec-rope-wheel-plane.md).
  status: open.

<a id="engine-strand-loss"></a>
- source_spec: `_bmad-output/implementation-artifacts/spec-rope-wheel-plane.md`
  summary: **ENGINE-STRAND-LOSS.** A Weight that swings on a rope hardly loses any swing and never comes to rest, so it keeps its machine awake for the whole Run. Nothing in the engine takes energy from a strand that bends where it is held, and the Weight declares no drag.
  evidence: A native probe on `cc025215`, a Weight on a straight rope of 1.8 m, 300 s, the longest Run. Swing to one side in the first and the last 10 s. Started at 0.5 rad with 4 kg, 0.863 m and 0.674 m, 22 % less; at 0.5 rad with 0.25 kg, 0.863 m and 0.711 m, 18 % less; at 0.05 rad with 4 kg, 0.090 m and 0.089 m, 1 % less. None of the three slept in 300 s. Control: a Weight of 4 kg hung at rest did not move and slept from about 0.5 s on. With the law of ENGINE-ROPE-WHEEL-PLANE a rope is free to swing out of the wheel's own plane, so more Weights show it: a Weight of 4 kg tied 0.06 m out of the plane goes on swaying over 0.021 m for 120 s, where it hung still before. One hung 0.18 m further out sways over 0.37 to 0.44 m, before 0.36 falling to 0.30 m. No swing gained energy.
  destination: a slice of its own, not part of ENGINE-ROPE-WHEEL-PLANE. Direction (coordinator, 30 December 2026): a general loss where a strand is held, so that free falls keep their speed; no extra drag on bodies.
  status: closed by [ENGINE-STRAND-LOSS](spec-strand-loss.md), 2 January 2027. A taut strand now rubs where it is held, so a Weight's tipping and spinning about its knot die down. The swing in line stays on purpose, for puzzles are built on it, and so such a Weight still keeps its machine awake.

- source_spec: `_bmad-output/implementation-artifacts/spec-named-el-239.md`
  summary: Coverage source sequence-task-530 has no exact proof-owner role; current owner-relation planning owns an explicit grant or disposition, not package registration.
  evidence: Planning Scoped Pass msg_4d53fb69bf0c retained this limitation; CurrentCapabilityInputsTests.NamedPackageClosureIsRequiredWithoutGrantingCompletion proves MissingScope and retained PlannedMode, no fabricated ModeContract or implementation eligibility, with an explicit resolved-owner control.

- source_spec: `_bmad-output/implementation-artifacts/spec-named-el-239.md`
  summary: Composition probes for EL-223 (todo-412), EL-241 (sequence-task-351) and EL-217 (todo-398); no missing-capability verdict is inferred from an untested composition. Each is tested on delivered primitives first, and a demonstrated missing contract goes to its own engine-first slice under REQ-12 (the loop protocol's capability probe).
  evidence: the Baseball contract's Code Map (`spec-named-el-239.md`). EL-223's passive cup carry/release test is dropped: owner answer OD8 replaced the plain cup with a perch (EL-223 §6).
  destination: EL-223, its [first planning step](../../docs/planning/elements/EL-223-passive-impact-scoop.md#el-223-first-planning-step)'s design probe (`named-el-223`); EL-241, the held, empty and blocked escapement compositions, and EL-217, the declaration-only chamber interlock, in each identity's own planning capability probe, from the compositions their specs state.
  status: open; each part closed by its identity's planning.

- source_spec: `_bmad-output/implementation-artifacts/spec-5-1-dynamic-box-rigid-body-upright-stability.md`
  summary: Apply the declared LinearDrag (body record byte 66) in the physics worker (own slice); balls currently roll without decay because the 0.95 resting-damping hack was deleted and the worker never read the drag.
  evidence: worker.js reads mass/gravity/COM/inertia but not offset 66; Basketball declares drag .04 1/s; ENGINE-CORE/ANIM suites pass without it (cumulative 46/46). RESOLVED by Story 6.1b (ENGINE-DRAG, `spec-6-1b-engine-drag-application.md`): the worker applies body record +66 as an exact per-substep decay after gravity, and declared ball rolling resistance (material record +14) stops rolling at every sphere contact.

- source_spec: `_bmad-output/implementation-artifacts/spec-4-2-mechanical-cosmetic-bindings.md`
  summary: ControlHint throws "An animation control is pending" when the single animation lease is busy (hint button, guidance visibility).
  evidence: Code trace Schedule.cs:127-141; pre-existing single-lease design from Story 4.1; reduced by the timer resend fix but not eliminated. RESOLVED by Story 4.3 (ANIM-1c): `BrowserWorkshopClient.ControlUi` queues the request and `PumpUiControls` sends it when the lease is free; unit facts `UiControlQueuesBehindTheLeaseAndSendsTheDeclaredHintClipWhenFree` and `QueuedRevealSurvivesAPendingPreparationAndSendsOnceItClears` (CuriousContraptions.tests/WorkshopActivationAnimationTests.cs).
- source_spec: `_bmad-output/implementation-artifacts/spec-4-2-mechanical-cosmetic-bindings.md`
  summary: Wire Endpoint controls cannot express a 0→1 ramp (From must equal To), so the worker substitutes 0→1 for ColourBlend endpoints.
  evidence: WorkshopHint.cs Validate and worker Program.cs branch; design wart from 4.1, harmless today.
- source_spec: `_bmad-output/implementation-artifacts/spec-4-2-mechanical-cosmetic-bindings.md`
  summary: Impulse occurrences start at control receipt time, not committed event time.
  evidence: Worker comment states committed-history capability is missing; cosmetic latency only.
- source_spec: `_bmad-output/implementation-artifacts/spec-4-2-mechanical-cosmetic-bindings.md`
  summary: `_contactPulses` is never pruned within a world and faults at capacity after ~35 h of continuous hits.
  evidence: Capacity 8 × 1601 × 16; prune completed pulses and make exhaustion a logged drop.
- source_spec: `_bmad-output/implementation-artifacts/spec-4-2-mechanical-cosmetic-bindings.md`
  summary: tools/e2e/workshop-driver.ts hard-codes the homebrew @playwright/mcp path and 1440×900 pixel anchors.
  evidence: Pre-existing from ENGINE-CORE stories; resolve playwright from a project dependency.
- source_spec: `_bmad-output/implementation-artifacts/spec-4-2-mechanical-cosmetic-bindings.md`
  summary: Palette values are retyped as Half fractions in part artwork instead of named palette constants.
  evidence: Pre-existing 4.1 pattern; AGENTS requires approved palette identities keep their types.
- source_spec: `_bmad-output/implementation-artifacts/spec-4-2-mechanical-cosmetic-bindings.md`
  summary: Stale-cadence ACK may null a contact pulse's request while the worker keeps emitting samples, throwing "does not own" after pause/resume mid-pulse (unverified, medium if true).
  evidence: Would be settled by a Chrome pause/resume during a bumper pulse.
- source_spec: `_bmad-output/implementation-artifacts/spec-4-2-mechanical-cosmetic-bindings.md`
  summary: Uncompiled legacy tests still reference deleted members (BumperPart.HitCount etc.).
  evidence: Pre-existing; covered by Epic 7 story 7-3 purge.
- source_spec: `_bmad-output/implementation-artifacts/spec-4-2-mechanical-cosmetic-bindings.md`
  summary: Worker impulse-slot admission (retransmit guard, envelope mismatch) is not unit-testable because Program.cs is not compiled into tests.
  evidence: Extract a shared slot type into CuriousContraptions.Animation and test it.
- source_spec: `_bmad-output/implementation-artifacts/spec-4-2-mechanical-cosmetic-bindings.md`
  summary: ValidateWorkshopRead compiles the full physics scene on every presented read on the main thread.
  evidence: Pre-existing; address at the named performance gate.
- source_spec: `_bmad-output/implementation-artifacts/spec-4-2-mechanical-cosmetic-bindings.md`
  summary: Earlier-epic uncommitted changes in MachineWorld.Gpu.cs (WorkshopFault cleared on Applied, Admitting guard, construct→ack rewiring) are undocumented and untested.
  evidence: Present in the pre-4.2 working tree; not this story's change.
- source_spec: `_bmad-output/implementation-artifacts/spec-4-2-mechanical-cosmetic-bindings.md`
  summary: SendAnimation comment overstates that a failed JS send faults the transport (JS animationControl throws without fail()).
  evidence: Murdoch pass-2 trace: every reachable throw path is already a faulted transport; wording fix or explicit fail() in the JS guard.
- source_spec: `_bmad-output/implementation-artifacts/spec-4-3-legacy-presentation-code-retirement.md`
  summary: A validator-admitted full free-play population (32 parts, 16 dynamic bodies, 16 sensors/guides, 8 triggers) is proven to compile but not to run on the live worker in Chrome.
  evidence: Murdoch 4.3 F5; belongs to the named stress/qualification gate (playable-first policy).
- source_spec: `_bmad-output/implementation-artifacts/spec-4-3-legacy-presentation-code-retirement.md`
  summary: Free-play Ramp palette row anchor (130,511) in tools/e2e/workshop-driver.ts is unexercised by any Chrome test.
  evidence: Murdoch 4.3 F4; first free-play Ramp e2e should confirm it.
- source_spec: `_bmad-output/implementation-artifacts/spec-4-3-legacy-presentation-code-retirement.md`
  summary: Capture feedback slots are keyed by position in Read.Captures rather than sensor id (unverified risk if a partial latch list were ever published).
  evidence: Blind hunter; Murdoch verified latch equality guards; settle by pinning "every compiled sensor is published in id order on every read".
- source_spec: `_bmad-output/implementation-artifacts/spec-4-3-legacy-presentation-code-retirement.md`
  summary: Uncompiled parts/, engine/ScenePhysicsAssembly.cs, tools/Ownership and ~45 uncompiled tests still reference the deleted presentation types; WorkshopConstruction.Receiver first-match accessor is ambiguous once multiple receivers are admitted.
  evidence: Epic 7 purge scope (stories 7-3/7-4); make the accessor single-or-throw or remove it then.
- source_spec: `_bmad-output/implementation-artifacts/spec-5-1-dynamic-box-rigid-body-upright-stability.md`
  summary: worker.js supportExtent for a box is computed once per tick from the tick-start orientation; stale for a rotating box inside a guide region.
  evidence: Unreachable today (guides target only WorkshopBall); recompute per substep when boxes become guide targets.
- source_spec: `_bmad-output/implementation-artifacts/spec-5-1-dynamic-box-rigid-body-upright-stability.md`
  summary: Broadphase AABB for a plane collider assumes a +Y normal; a tilted static plane would be culled.
  evidence: Only the +Y bench plane exists; reject non-+Y planes at admission or derive the AABB from the normal when needed.
  status: **resolved** by `ENGINE-SPATIAL-QUERIES` (D7, 20 December 2026): a plane's tight box is its half-space within ±100 m of its point along any normal, and `SpatialQueryTests.ABoxRestsOnATiltedPlaneAndABallRollsDownIt` runs a 15° plane.
- source_spec: `_bmad-output/implementation-artifacts/spec-5-1-dynamic-box-rigid-body-upright-stability.md`
  summary: Joint 4x4 manifold solve falls back to sequential rows whenever any row would go negative (typical mid-topple), mixes soft/speculative row scales, and allocates per substep.
  evidence: Blind/edge-case hunters; Murdoch probes show stable rest (0.39 mm, no creep) so quality not performance is at stake; address at the named performance gate.
- source_spec: `_bmad-output/implementation-artifacts/spec-5-1-dynamic-box-rigid-body-upright-stability.md`
  summary: Box-on-Ramp/Wall contact and the 16-dynamic-body rejection are proven in Node/unit only, not in Chrome.
  evidence: Murdoch F6; Story 5.2's domino_effect has no Ramp (bench cascade only), so the Chrome proof of Box-on-Ramp/Wall contact remains open for a later slice (CAT-014 or the first Ramp-routed box level); the 16-body rejection stays unit-proven.
- source_spec: `_bmad-output/implementation-artifacts/spec-5-1-dynamic-box-rigid-body-upright-stability.md`
  summary: The physics worker is JavaScript doubles, not the wasm-simd128 f32 kernel AGENTS.md describes.
  evidence: Murdoch F10; pre-existing architecture gap, roadmap Epic 16 / named performance gate.
- source_spec: `_bmad-output/implementation-artifacts/spec-5-2-domino-cascade-orientation-threshold-sensor.md`
  summary: The host does not cross-check an orientation sensor's fired state against the committed body pose; fired state is worker-trusted like contact triggers.
  evidence: Blind hunter; recorded design decision; a host-side pose check from the motion piece would make it verifiable.
- source_spec: `_bmad-output/implementation-artifacts/spec-5-2-domino-cascade-orientation-threshold-sensor.md`
  summary: Precision slider is shown for DominoEffect but has no effect; CAT-023 "striker must not directly hit the second tile" is unasserted.
  evidence: Blind hunter; difficulty/nudging and campaign tuning belong to Epic 15.
- source_spec: `_bmad-output/implementation-artifacts/spec-5-2-domino-cascade-orientation-threshold-sensor.md`
  summary: worker.js supportContact resolves exactly parallel support edges to an endpoint; node-cost rule duplicated in WorkshopActivationCompiler and WorkbenchCapacity.ValidateConnected; per-sensor linear body search per substep; clip-id uniqueness has no observing test.
  evidence: Murdoch F2 (finite, non-launching), blind hunter, verification-gap; quality/performance gate items.
- source_spec: `_bmad-output/implementation-artifacts/spec-6-1-bowling-ball-dynamic-sphere.md`
  summary: Apply the declared LinearDrag (body record byte 66, Basketball and Bowling ball 0.04 1/s) in the physics worker. Required before CAT-014's "both balls rest without jitter" acceptance can hold; today struck balls keep rolling (the two-lane e2e asserts vertical rest and lane containment, not a stop).
  evidence: harness two-lane fact shows both balls rolling at 0.6–0.8 m/s after 5 s; Story 6.1 Never: drag application. destination: roadmap slice ENGINE-DRAG (vertical-delivery ordered-roadmap note), immediately after CAT-014. RESOLVED by Story 6.1b (ENGINE-DRAG): linear drag plus declared rolling resistance (Basketball 0.035, Bowling ball 0.03); the harness two-lane fact and `cat-014` tests 1 and 4 assert both balls below 0.02 m/s from 6 s and under 1 mm of movement over the following second.
- source_spec: `_bmad-output/implementation-artifacts/spec-6-1b-engine-drag-application.md`
  summary: Rolling resistance is scoped to static supports (a dynamic body against a static one) to preserve the marginal CAT-014 Domino outcome. A ball rolling across a dynamic body (for example a lying Domino) is not decelerated by its coefficient while on it.
  evidence: in the two-lane strike the Bowling ball rolls over the tile's top edge for about 0.26 s; with the row applied between the two dynamic bodies, that support phase alone (not the impact substeps) turns the marginal Bowling-lane topple (90°) into a rock (about 11°; harness sweep 10.6°). RESOLVED by the owner decision of 9 Oct 2026 (spec 6.1b Spec Change Log): rolling resistance acts at every sphere contact with the reaction on the partner, the Bowling ball became 0.28 m / 4 kg, and the unchanged two-lane geometry still separates the kinds (Basketball lane 3.5–9°, Bowling lane 90° for release centres 0.8–1.4 m; harness fact "ball rolling on a dynamic box slab" pins the every-contact row).
- source_spec: `_bmad-output/implementation-artifacts/spec-6-1b-engine-drag-application.md`
  summary: Declared linear drag 0.04 1/s alone is below the committed binary16 velocity resolution in free flight: its per-tick decrement (0.017% at 240 Hz) rounds back at 240 Hz and at most magnitudes at 120 Hz, so a flying ball keeps its horizontal speed. On the bench the rolling-resistance decrement carries it.
  evidence: harness drag fact needs the 0.125 1/s bound to survive every cadence (0.05% per 240 Hz tick); docs/gpu-f32-physics.md game-grade envelope "Committed Velocity Resolution". destination: Story 6.1c ENGINE-F32-VELOCITY (f32 committed velocity; owner decision 9 Oct 2026). RESOLVED by Story 6.1c: committed velocity and angular velocity are f32 in the body record, motion piece and response record; harness facts show declared drag 0.04 slowing a flying ball as 2e^-0.04t within 1% on every committed tick at 60/120/240 Hz, and a 5 m/s rolling Basketball decelerating on every 240 Hz tick and resting (about 16 s); the 0.125 drag fact now holds within 1%.
- source_spec: `_bmad-output/implementation-artifacts/spec-6-1-bowling-ball-dynamic-sphere.md`
  summary: CAT-014 "Domino/lever loading against a matched Basketball control" — the lever half is unproven because the Impact lever is not admitted.
  evidence: requirements CAT-014; Story 6.1 proves only Domino loading. destination: the ELEMENT-n slice for CAT-034 Impact lever (its place in the current programme, `docs/planning/invest/vertical-delivery.md`), which must add the Bowling vs Basketball lever-loading control.
- source_spec: `_bmad-output/implementation-artifacts/spec-6-1-bowling-ball-dynamic-sphere.md`
  summary: Domino offset centre of mass (CAT-023 requirement) re-deferred explicitly as a Domino item; CAT-014 ships homogeneous spheres only.
  evidence: Story 6.1 Never: offset centre of mass; requirements CAT-023 delivery notes. destination: roadmap slice CAT-023c (vertical-delivery ordered-roadmap note), a CAT-023 follow-up row.
- source_spec: `_bmad-output/implementation-artifacts/spec-6-1b-engine-drag-application.md`
  summary: Rolling-resistance details unpinned or approximate: larger-of-pair radius and Crr rules have no mutation-killing test; per-axis diagonal angular masses (no 2x2 block) against anisotropic dynamic boxes; row order vs normal rows unobservable; rolling torque on speculative (not yet touching) contacts; no re-clamp after the restitution pass (resolved: added by Story 6.1c, pinned by Story 6.1d); worker has no guard for negative/NaN Crr (host admission validates); e2e rest window measured by wall clock not committed ticks.
  evidence: Murdoch pass 3 L1; verification-gap, edge-case and blind-hunter pass 2. destination: physics quality pass with Story 6.1c or the Epic 16 qualification gate.
- source_spec: `_bmad-output/implementation-artifacts/spec-6-1b-engine-drag-application.md`
  summary: docs/gpu-f32-physics.md:12 says in the present tense that the solver is implemented in C# compiled to WebAssembly.
  evidence: Murdoch pass 3 L3 (pre-existing). destination: Story 6.1c docs update. RESOLVED by Story 6.1c: the paragraph states WASM SIMD as the target and the JavaScript module worker (f32 velocity, binary16 pose commits) as today's solver.
- source_spec: `_bmad-output/implementation-artifacts/spec-6-1c-f32-committed-velocity-precision.md`
  summary: The clamp headroom shrank from 1/512 (binary16 rounding) to 2^-20 (f32 rounding), so the relax sweeps and restitution pass (which run after the pre-integration clamp) could otherwise commit a speed the host rejects; Story 6.1c therefore clamps again after those passes. No harness or Chrome fact drives a contact past the envelope, so the second clamp is pinned only by inspection.
  evidence: worker.js substep order (clamp, integrate, relax, restitution, clamp); the envelope-clamp harness fact has no contact. destination: Epic 16 qualification gate (extreme-speed contact cases). RESOLVED by Story 6.1d: the harness fact "a heavy body striking a light one at the envelope" drives restitution past 64 m/s in the last substep of a tick (a mutant without the second clamp commits 126.7 m/s), and a direct `settleVelocity` fact pins the end-of-substep guard (a finite velocity of any size clamps; only a non-finite component drops the motion).
- source_spec: `_bmad-output/implementation-artifacts/spec-6-1d-velocity-hardening.md`
  summary: Above about 5 m/s the contact rows act intermittently on a rolling sphere: at 240 Hz the spin stays constant for runs of ticks while drag alone slows the speed, then friction re-couples the ball (10 m/s: 6 stalled ticks in the first second; 20 m/s: 28; 30 m/s: 65; 40 m/s: no rolling resistance for the first ~100 ticks). The average deceleration over a second matches $(5/7)(C_{rr}g + c\,v)$ within 10% up to 30 m/s (9% short at 40 m/s). Not a precision effect (f32 steps are about $10^{-6}$ m/s at these speeds); likely the TGS relax pass seeing the rotated contact anchor of a fast-spinning sphere as separation. Gameplay ball speeds stay below this range today.
  evidence: scratch probes over 5–40 m/s (spec 6.1d Implementation Notes); harness facts pin the per-tick claim at 5 m/s and the rate at 20 m/s; `docs/design/physics-core-and-soa.md` (§7 Game-Grade Numerical Envelope) is narrowed accordingly. destination: physics quality pass or the Epic 16 qualification gate (high-speed rolling contact).
- source_spec: `_bmad-output/implementation-artifacts/spec-6-1d-velocity-hardening.md`
  summary: Motion pieces (pre-existing, unchanged by 6.1d): the worker writes each piece from the pose at the end of its substep but labels it with the substep's start ordinal, so between-tick samples lead the physics by one substep (about 2 ms); and it writes the body origin into the lanes the host reads as the centre-of-mass cell, which agree only while the local centre of mass is zero (true of every compiled body today; the CAT-023c offset-COM Domino will break it).
  evidence: worker.js motion piece recording (start = sourceOrdinal + s after the substep's integration; cell/local from the body origin) against `PhysicsMotionRead.TrySample` (extrapolates from the start ordinal; subtracts the rotated local COM). destination: CAT-023c (offset centre of mass) or the presentation qualification gate.
- source_spec: `_bmad-output/implementation-artifacts/spec-6-1d-velocity-hardening.md`
  summary: Two e2e driver gaps (Murdoch pass 2, Low).
    - **Run acknowledgement:** the one-acknowledgement-per-input check runs without settle frames for Run (`settle=false`). A late duplicate acknowledgement can escape it if it arrives before the next command starts.
    - **Save size:** the save-slot check hard-codes `SAVE_BYTES = 5720` instead of deriving it from the C# codec. A codec change fails loudly but needs a driver edit.
    - **Accepted limitation:** Construct and Save both end in Build mode, so their acknowledgements are told apart only by order and the save-slot check.
  evidence: `tools/e2e/workshop-driver.ts:441`; `engine/gpu/WorkshopSaveCodec.cs:12,22`.
  destination: the next e2e driver change, or the Epic 16 qualification gate.

- source_spec: `_bmad-output/implementation-artifacts/spec-6-4-passive-springboard.md`
  summary: Make the inherited E2E MCP/Playwright dependency resolution portable across installation locations before qualifying another test environment.
  evidence: BMAD B7; workshop-driver.ts already bootstraps /opt/homebrew/lib/node_modules/@playwright/mcp/package.json, and the new Springboard PNG assertion resolves through that same installation. A differently installed environment cannot launch the existing driver; current Chrome proof uses the declared installation. Resolve the harness dependency and its PNG consumer together without claiming current cross-environment qualification.

- source_spec: `_bmad-output/implementation-artifacts/spec-engine-restitution.md` (review R2-1)
  summary: "Engine: simultaneous/supported-impact restitution" — supported impacts lose bounce. Restitution is solved per manifold, not simultaneously over an island, so an impact through a resting dynamic body loses bounce fidelity: the resting body's contact with its support has about zero approach at the substep start, absorbs the push from the bounce and never returns it. Owner: engine (physics solver). Must be checked before any dynamic plank, crate or seesaw element is delivered.
  evidence: Reproducer `ReviewRound2Apex.ApexOnRestingDynamicBox` (`evidence-engine-restitution-review/round2/probes/ReviewRound2ProbeTests-candidate.cs.txt`; logs `apex-candidate.log`, `apex-base.log`): a ball (r 0.12 m, 0.6 kg) dropped 0.6 m onto a box (half 0.3 × 0.1 × 0.3) resting on the bench, all material (e, 0.1, 0.4); apex over drop height after the first impact. e = 0.55, 2 kg box: 0.020 (base 0.050) against ≈ 0.091 on a static support of the same top (e² of the pair 0.0914). e = 0.55, 0.5 kg box: 0.006 (base 0.011). e = 1, 0.3 kg box: 0.45 (base 0.19); e = 1, 2 kg box: 0.44 (base 0.57). Not an energy gain; current catalogue reach is negligible (a ball onto a Domino gives e² ≈ 0.0008, and balls cannot rest on balls).
  destination: its own engine slice (simultaneous island restitution or an equivalent supported-impact model), before the first dynamic plank, crate or seesaw element.
  status: **resolved** by `engine-supported-impact-restitution` (published `a39014f4`, receipt `3df93f14`, both on main). Its remaining eight-point group cut is deleted by `ENGINE-ROW-KERNEL` (its *Deletes*: the 8-point restitution cut and the restitution group's own union-find).

- source_spec: `_bmad-output/implementation-artifacts/spec-engine-restitution.md` (coordinator deferred item, 24 Oct 2026)
  summary: Test-host SIGSEGV under concurrent load. Owner: engine/test infrastructure. The xUnit test host has twice crashed with exit code 139 (SIGSEGV) in the full native suite with no failing test.
  evidence: (1) 9A.32 implementer run, exit 139 after 2045 tests (`evidence-9a-32/candidate/review-fix-test-run1-crashed-139.txt`; spec-9a-32-domino.md, review-9a-32-domino.md "Crash investigation"). (2) Restitution reviewer run, SIGSEGV after 848 tests while probe builds ran concurrently (`evidence-engine-restitution-review/round2/test-full-run1-crashed.log`). Both were unreproducible in isolation: reruns on the same binaries passed in full.
  destination: test infrastructure investigation (collect a native crash dump on the next occurrence; `--blame-crash` only on CuriousContraptions.tests with `--blame-crash-dump-type mini`).

- source_spec: `_bmad-output/implementation-artifacts/spec-10-2a-weight.md` (F1; coordinator decision, 24 Oct 2026)
  summary: Next engine slice "Engine: lying cylinder axial creep" (shared 10.1 defect, not the Weight's). A cylinder that drops onto its side can settle with its axis tilted about 1.5 × 10⁻⁴ rad and then creeps along its axis at about 0.05 mm/s indefinitely (0.5 mm in 14 s), with its read velocity frozen at a small constant.
  evidence: Reproduced with a plain LawScene cylinder (no package): r 0.3517, h 0.2793, 4 kg, material (0.08, 0.1, 0.3, Crr 0.03), rolled down a 15° box ramp whose bottom corner (not its top face) meets the bench, so it drops ~0.17 m onto its side. A bench roll without a drop, a cylinder set down on its side, and the Weight resting on its side do not creep. Probe source and log: `evidence-10-2a/probe/`; entry check: the 10.2a roll test with the drop ramp goes red (`evidence-10-2a/mutations/m10-drop-ramp-creep-discrimination.log`, `m11-drop-ramp-post-stop-check-only.log`).
  destination: its own engine slice, next after 10.2a (entry check: the drop-ramp case); 10.2a keeps the flush-ramp roll test. RESOLVED by the engine slice "lying cylinder axial creep" (`spec-engine-cylinder-creep.md`, commits 02593110 and 60d6a14c): the friction row resists only the rolling axes of each manifold's curved supports, and every normal row takes one rule with a manifold-coherent slop band, so a lying cylinder dropped, set down level or set down tilted rests without walking and the 10.2a Weight's flush-ramp roll runs straight (`WorkshopPhysicsLawCylinderTests`; Resting Drift row of `docs/gpu-f32-physics.md`). The residuals it measured moved to the next entry.

- source_spec: `_bmad-output/implementation-artifacts/spec-engine-cylinder-creep.md` (owner decision "Land M1+M2, follow-up", 25 Oct 2026)
  summary: The axial-creep residuals, split (coordinator, 25 Oct 2026) into three engine slices. (a) M3, sub-f32-step orientation levelling: a residual tilt below about 5 × 10⁻⁶ rad whose per-substep levelling increment is below the ulp of the quaternion's large components is never levelled while the contact rows keep asking for the levelling rock, so the centre walks along the axis at up to 2.2 × 10⁻⁵ m/s (180 of 200 random lying drops, 126 of them with the rotation bit-frozen). (b) D4, the drop-ramp landing yaw kick: the 10.2a Weight landing on its side from the 15° drop ramp takes a one-off yaw of about 1.8 × 10⁻⁴ rad from unequal friction at the two generator ends (dependent on the friction rows' solve order), 1.25 mm off straight over 7 m. (c) The rank-3 cap block: a cap resting on a plane gives four coplanar points whose normal Jacobians span three motions, so `SolveNormalBlock`'s 4×4 coupling matrix is invertible only through its diagonal regularisation and returns a large alternating null-space solution that falls back to the sequential per-row solve (52–62 % of block solves in the rod diagnosis).
  evidence: Historical measurements and traces remain in the draft spec [`spec-engine-orientation-levelling-draft.md`](spec-engine-orientation-levelling-draft.md). Current orientation acceptance is the owner's adopted fixed-reference displacement policy in `docs/design/physics-core-and-soa.md` (§7 Game-Grade Numerical Envelope), with original seeds/windows, angular/support/speed and independently budgeted energy bounds preserved. The older nanometre/resting-speed pins are superseded, not current prerequisites.
  status: **resolved.** (c) `engine-cap-block` is published (`6ed1a3e0`); (b) `engine-two-point-friction` passed terminal review at `3462ad83`; (a) `engine-orientation-levelling` is published (`bb35e8c4`) (sprint status). Historical measurements above remain evidence.

- source_spec: `_bmad-output/implementation-artifacts/spec-engine-cylinder-creep.md` (review, deferred)
  summary: The prismatic `PrismaticConstraintSolver.SweepConstraints(List<SimJoint> joints, bool useBias)` takes a bool for a closed set (bias on in the solve pass, off in the relax pass), against the AGENTS enum rule.
  evidence: `CuriousContraptions.Simulation/PrismaticConstraintSolver.cs:118`; callers `CuriousContraptions.Simulation/WorkshopPhysicsEngine.cs:888` (true) and `:952` (false) and `CuriousContraptions.tests/WorkshopPhysicsLawPrismaticTests.cs:257-267`. Pre-existing; flagged by the Blind Hunter and Edge Case Hunter in the creep review.
  destination: `ENGINE-ROW-KERNEL`, which deletes `PrismaticConstraintSolver` (its *Deletes*) and gives every row one typed pass, the `SolverPass` enum (Push, Relax, PostBounce, Kick) of `Solve(view, pass)`.
  status: **resolved** by `ENGINE-ROW-KERNEL` (12 December 2026), by deletion: `PrismaticConstraintSolver.cs` is gone and every row is solved by `IslandKernel.Solve(view, SolverPass)`.

- source_spec: `_bmad-output/implementation-artifacts/spec-engine-cylinder-creep.md` (Edge Case Hunter, 25 Oct 2026; maybe-false)
  summary: Historical uncertainty (25 Oct): a single-point curved-side contact resists rolling only about its own axis, so pitch might be insufficiently constrained without a second normal row. Current production Crr 0 versus 0.1 controls establish absence of unwanted pitch damping in the named rocking scenes; they do not establish general singleton levelling. Actual axial rolling still slows.
  evidence: `ARockingLyingCylinderIsDampedByItsNormalRowsAndNotByRollingResistance` at pitch 0 and .01 rad retains the rocking peak and first-commit pitch within independently derived bounds; `RollingResistanceOnTheCurvedSideBringsABenchRollToRestAndWithoutItTheRollContinues` supplies the rolling-positive control. Retry sessions 44345 and 50282 passed in [combined native output](evidence-engine-orientation-levelling/retry-first-native.log) and [affected controls](evidence-engine-orientation-levelling/retry-affected-native.log). Separately, `ATiltedBodyLevelsWithinTheRestingAllowance` at 60/120/240 Hz and all 200 original `LyingDropsComeToRestLevelWithinTheRestingEnvelope` cases establish bounded resting excursion, tilt, support/penetration and speed throughout their named 4–10 s windows; strengthened checks passed in repair session 20434, 18/0/0, [repair output](evidence-engine-orientation-levelling/retry-review-repairs.log). The .01 rad rocking declaration separates its initial low-end singleton support from the high end's speculative margin; it does not prove that support remains singleton throughout levelling.
  destination: This slice records only those named native results. Broader singleton levelling remains explicitly unverified and belongs to the next affected curved-side geometry investigation under the existing rolling-axis rule; no alternate-law comparison is required. Independent retry review and later browser/global qualification remain separate.

- source_spec: AGENTS.md "tests assert behaviour, not hashes" (owner, 24 Oct 2026); coordinator count, 25 Oct 2026
  summary: About 57 test files still use hash or byte-identity patterns, including the save re-encode asserts `Assert.Equal(bytes, WorkshopSaveCodec.Encode(reloaded))` at `CuriousContraptions.tests/ContactWorkInstanceTests.cs:102` and `CuriousContraptions.tests/SliderInstanceTests.cs:145`.
  evidence: A pattern grep at d87b6a1e (SHA-256/hash helpers, byte-sequence equality, bit- or byte-identical wording) finds 52 C# test files and 7 node test files; each still needs reading to tell an output pin from an allowed fixture-integrity or input use.
  destination: `test-behavioral-hygiene` (epics.md stabilization contracts), which inventories every removed assertion and its behavioural replacement.

- source_spec: `_bmad-output/implementation-artifacts/spec-ci-harness-determinism.md` (review pass 1)
  summary: Remaining wall-clock waits in the game-runtime node harnesses (docs/testing-guidance.md rule 7: no wall-clock sleeps). They are `tools/workshop-animation-clock.test.mjs`'s 20 ms `settle`, the 5 ms retry pause inside `tools/workshop-clock-ring.test.mjs`'s bounded exchange loop, and `tools/workshop-observation.test.mjs`'s `until`, which polls a positive condition in 1 ms steps under an attempt deadline. Each should wait on the deciding event or a deterministic quiescence point instead.
  evidence: Not CI failures today. The two that failed (client-lifecycle test 15, observation test 1) and the observation absence checks were made event-driven in this slice.
  destination: the JS-to-TypeScript conversion slice (AGENTS.md TypeScript rule), which rewrites these harnesses.

- source_spec: `_bmad-output/implementation-artifacts/spec-engine-cap-block.md` (HALT, 25 Oct 2026)
  summary: The soft push-out of a deep single-point penetration gains energy. In `FreshSeedDropsGainNoMoreEnergyThanTheBoxControlAndTheSlop`, CylinderOntoBox (Dead) case 179 gains 2.447 mJ in one tick at tick 97. The only contact that tick is a single cylinder-rim-on-box-edge point (feature 0x4042, normal ≈ (0.73, 0.68, −0.09)), 6.5–7.0 mm deep. The solve pass climbs 0.034 → 0.043 N·s per substep (approach −0.12 to −0.15 m/s), and the relax pass falls 0.0087 → 0. This trajectory is only reached when the block solve changes earlier ticks; on main the case stays within its bound.
  evidence: The cap-block attempts (`engine-cap-block-attempt.patch`, spec Change Log iterations 1–2) show it under every block design, while every contact in the jump tick is single-point. Settle it by bounding the soft push-out velocity for deep single-point penetrations to the envelope (`docs/design/physics-core-and-soa.md` §7 energy bound) and proving the gate on the trajectory.
  destination: `engine-single-point-penetration` ([spec](spec-engine-single-point-penetration.md)), before friction resumes and cap-block retries. The retained friction candidate reproduced 2.408196586 mJ > 2.244929245 mJ. The derived 0.012 m/s normal recovery candidate passes 258 retained-candidate integration cases, including exact case 179, unchanged full energy gates and original/reversed drop controls; full native proof, Auto review and publication remain pending. The earlier cap-block evidence above remains historical, not a waiver.

- source_spec: `_bmad-output/implementation-artifacts/spec-engine-cap-block.md` (HALT, 25 Oct 2026)
  summary: Under the minimum-norm block, box-on-box contacts gain energy over the slop, which raises the gate's own control bound: Dead to 3.156 mJ and Rolling to 6.077 mJ, against about 2.0 mJ before. Resting faces also drift (4 of 60 boxes over 1e-9 m/s), because load distribution moves the per-point friction limits.
  evidence: Spec Change Log iteration 2; `engine-cap-block-attempt.patch`.
  destination: `engine-two-point-friction` (a central friction anchor for multi-point manifolds), then the `engine-cap-block` retry.

- source_spec: `_bmad-output/implementation-artifacts/spec-elements-visible-solid-sweep.md`; `_bmad-output/implementation-artifacts/spec-elements-visible-solid-remainder.md` (part A, decision D3); `_bmad-output/implementation-artifacts/spec-elements-visible-solid-remainder-b.md` (part B, decision D8)
  summary: Per-instance collider growth from visible = solid. Static colliders per instance rose from 2 to 15 for the Counter, to 10 for each of the five logic gates, to 9 for the Latch, to 7 for the Hold timer and the Clock, and to 5 for the Pressure plate. Visible-solid remainder part A adds the Rope anchor from 1 to 2, the Pulley from 2 to 4 and the Fan's static base body from 1 to 3 (the Fan's airflow samples scan the two added colliders too). Part B adds the Conveyor's carrier from 6 to 7 and its roller from 1 to 2, the Linear pusher's frame from 2 to 8 and its head from 2 to 3, and the Wound spring's housing from 4 to 5. Broadphase, narrowphase pair count and compiled table size grow with them.
  evidence: Not measured. A bench of many logic parts is the worst case.
  destination: the named performance qualification gate (P0-034), which profiles affected workloads.

- source_spec: `_bmad-output/implementation-artifacts/spec-elements-visible-solid-remainder.md` (part A, the Pulley rim); `_bmad-output/implementation-artifacts/spec-elements-visible-solid-remainder-b.md` (part B, coordinator decision 1 of 25 November 2026)
  summary: Binding-turned solids of revolution have static colliders and no surface velocity. Part A's Pulley rim (`col_visual_rim`) and part B's Conveyor output wheel (`col_pulley_out`) are static colliders while a presentation binding spins their art about its own axis. Observable gameplay difference: a ball touching the spinning rim gets no tangential push (the Conveyor's input wheel rides the roller's hinge body and does).
  evidence: Review pass 1 of part B (findings BH4, ECH2, VG3, IA-b, F3; run-log E6). `ReverseTransmissionArtTests.NativeSceneAppliesWheelPosesConveyorWitnessAndEvaluatedLinkArtwork` proves the drawn output wheel keeps its centre and axis on its static collider while its spoke turns; a driven surface on it needs a declaration and capability change a repair slice may not make.
  destination: owner, the engine programme's surface-velocity capability; retry condition, a lesson needs a ball driven by a spinning wheel's rim.

<a id="pulley-lesson-weight-start"></a>
- source_spec: `_bmad-output/implementation-artifacts/spec-elements-visible-solid-remainder.md` (part A, "Running beside other work")
  summary: The two planned lessons `counterweight` and `pulley_depth` place the 4 kg Weight with its eye through the Pulley's drawn rim (eye 0.423 m below the rim's centre, in one plane since 1 January 2027). With the rim solid (part A) that start is an initial overlap, which construction refuses for a dynamic body inside a hollow collider. No authored level in `content/puzzles.json` is affected today; the two lessons are planned only.
  evidence: `engine/gpu/WorkshopPhysicsCompiler.cs:498–523` (refusal of a dynamic body that starts inside a hollow solid); the Pulley's `col_visual_rim` torus (centreline 0.315 m since 31 December 2026, 0.4 m when this was found; tube 0.035 m, centred in the Pulley's frame since 1 January 2027) and, since 1 January 2027, the two flanks of its groove (centreline 0.41 m, tube 0.03 m, 8 cm to each side). `pulley_depth` was measured once with the groove, its Switch in place and its Weight 0.2 m lower: its two Pulleys are 2 m apart in depth, so the rope leaves each wheel at about 27°, over the flank. It stays on both wheels for 30 s, and the load reaches the Switch's height after 0.8 s. Whether the lesson is then solved was not looked at. Without the Switch to stop the load, the rope comes off both wheels after 1.4 s, and it does so in one plane too.
  destination: the early level proof slice of `counterweight` and `pulley_depth` (after the engine programme), which lowers each solution's Weight by 0.2 m so that it clears the rim, and proves the lessons natively. Measured on 30 December 2026 with both machines rebuilt by hand: 0.1 m lower is still refused, 0.2 m lower the load reaches the switch ([SPEC-rope-creep](spec-rope-creep.md)).

- source_spec: `_bmad-output/implementation-artifacts/spec-10-3a-lever-locators-revolute-wire.md`
  summary: `ui/WorkshopConnections.cs:166-171` `SocketWorld` places every port in its part's frame and ignores `PortDescriptor.Body`. A body-owned port is anchored in its moving body's frame, so its endpoint is drawn off that body when the body is not at the part's pose (for the Impact Lever, whenever `initial_angle` is not 0 or the beam turns).
  evidence: Code trace at `2ee79e8b`. Story 10.3a fixed the locator contract and the runtime hinge and left this file untouched by spec rule. Today `SocketWorld` draws only non-rope links (`RefreshConnectionArtwork`), and the only body-owned ports are the lever's rope ties `TieA`/`TieB`, whose artwork comes from the committed rope spans. So no current link shows the defect; the first body-owned electrical or activation port, or any reuse of `SocketWorld` for rope sockets, would.
  destination: a follow-up UI slice that resolves a body-owned port through its body's committed pose; its browser proof joins the post-catalogue E2E phase.

<a id="lever-equal-load-indefinite-balance"></a>
- source_spec: `_bmad-output/implementation-artifacts/spec-10-3a-lever-locators-revolute-wire.md` (owner decision, 1 November 2026)
  summary: Open item: Story 10.3's acceptance "an equal load placed on both arms remains balanced indefinitely" is not met. The Impact Lever's hinge is frictionless, and loads resting on top of the beam make an unstable equilibrium.
  evidence: An equal 4 kg Weight pair at x = ±1.2 m tips past 0.01 rad at about 8 s and then goes to a stop. Story 10.3a's diagnostic probe, with the weights resting on the beam top, grew at about 1.4/s, matching the analytic inverted-pendulum rate. `SymmetricalLoadBalance_RemainsBalanced` asserts that pair only over its 3 s play window. CAT-034 fact 17's 10 s Basketball balance (`EqualBallLoads_StayBalancedForTenSeconds`) passes, but only because the scene is mirror-symmetric; nothing holds the beam.
  destination: a separate engine slice. It adds a declared pivot holding mechanism (friction or detent) and re-qualifies the lever tests against the indefinite-balance acceptance.
  status: **Resolved by Story 10.3b** (`spec-10-3b-lever-pivot-hold.md`). Every revolute hinge declares a Coulomb friction torque. The generic velocity-level friction row is clamped to ±τ·h per substep, and the Impact Lever declares 2 N·m. The 4 kg pair stays within 0.01 rad for a whole 30 s run, with no creep or walking. A 0.1 N·m Basketball imbalance is held, and loads at 0.8·τ and 1.25·τ hold and tip respectively (CAT-034 Open question 5).

- source_spec: `_bmad-output/implementation-artifacts/spec-10-5-trampoline.md` (review loop 1 amendment)
  summary: The Trampoline's bed visual is a flat slab that the committed surface deflection translates downward (`CommittedSurfaceDeflection` on `Visual/Visual_Bed`). CAT-065 §2 "Membrane skin" asks for the 24 × 18 direction-aware grid skin: per-patch dents falling off as (1 − f²)², the skin kept below each patch's rounding sphere, a flat lower bound under flat features, neighbour reach limits and frame edges held at the rest height (harvest rows 12 and 31).
  evidence: Story 10.5 ships one committed per-surface read (`CompliantSurfaceRead`: frame, deepest engaged deflection). A grid skin needs a per-patch committed read (position and rounding radius per engaged body) and a deformable mesh binding kind, neither of which exists.
  destination: a later presentation refinement slice on the animation worker; its browser proof joins the post-catalogue E2E phase.

- source_spec: `_bmad-output/implementation-artifacts/spec-10-5-trampoline.md` (deferred, medium)
  summary: The compliant membrane samples every collider of every dynamic body for every surface twice per 480 Hz substep (force pass and contact-state pass), with no footprint or AABB prefilter.
  evidence: `CuriousContraptions.Simulation/WorkshopPhysicsEngine.cs` `ApplyCompliantMembranes` and `UpdateCompliantContacts`. Not measured.
  destination: the named performance qualification gate (P0-034).
  status: **resolved** by `ENGINE-SPATIAL-QUERIES` (D10, 20 December 2026): both passes read the bodies in the surface's footprint prism from the query interface (the update also its engaged bodies) and each body's own colliders from its collider range; `SpatialQueryTests.CapabilityWorkIgnoresBodiesOutsideItsVolume` holds the visits constant as outside bodies grow.

- source_spec: `_bmad-output/implementation-artifacts/spec-engine-spatial-queries.md` (D12, coordinator Scoped Pass, 20 December 2026)
  summary: The query interface has box and cylinder regions only; there is no collider-exact cone region. Airflow needs none, because its receivers are declared samples, so its cone takes box candidates and its exact per-sample test.
  evidence: `SpatialQueries.Region` takes `HollowPartner` regions (box, cylinder); Physics Core §3.3 item 2 names the owner.
  destination: the first consumer that needs a collider-exact cone (`ENGINE-OPTICAL` or Story 14.0) adds it to the one query interface.

<a id="compliant-surface-friction"></a>
- source_spec: `_bmad-output/implementation-artifacts/spec-10-5-trampoline.md` (owner decision, 2 November 2026)
  summary: Compliant surfaces have no tangential friction or rolling resistance. The membrane pushes only along its normal, so a load on the Trampoline bed slides freely along it until a rail stops it. CAT-065 §2 records this as a residual.
  evidence: Story 10.5 review loop 4: a 1 kg Weight thrown onto the bed by a 12 m/s straddle still drifts at about 0.4 m/s after 8 s (`ABodyThatTipsFullyOntoTheBedSettlesWithEverySampleOnTopAndItsSagWithinTheOffsetBias`, which therefore bounds only states and sag, not drift). The owner deferred the law on 2 November 2026 rather than build it inside Story 10.5.
  destination: a separate engine slice. Intended law: tangential friction (and rolling resistance for spheres) applied per bearing sample, energy-removing only, with its own edge-case analysis (crossing the footprint edge, offsets, stroke floor contact, stacked loads); it then re-qualifies the Trampoline's resting and sliding cases. It must also re-derive `ABodyLeavingTheFootprintBelowTheRestPlaneIsDisarmed`, which relies on free sliding to force the under-rail exit (Story 10.5 loop-5 Blind 5).

<a id="engine-supply-demand"></a>
- source_spec: `_bmad-output/implementation-artifacts/spec-engine-revolute-drive.md` (owner decision, 3 November 2026)
  summary: Supply to a drive is binary. A closed PowerIn route enables a prismatic or revolute drive, but the drive's work does not debit the source's finite store, so a Battery never runs down by driving a Motor or a Powered Gate. EL-196 asks that a finite store supply its loads through bounded energy and power.
  evidence: `engine-revolute-drive` commits each hinge's positive drive work (`PhysicsGpuAbi.ReadRevoluteState`) but debits nothing. `ElectricalSupply.Reserve` grants only store charging and electrically fed airflow (`CuriousContraptions.Simulation/WorkshopPhysicsEngine.Supply.cs:107`), which the source pays through `SourcePayment` (`:114`, `WorkshopPhysicsEngine.ContinuousCommit.cs:61`). CAT-042 open question 4 (whether motor work debits a finite battery store) was decided by the owner on 3 November 2026: deferred to its own slice.
  destination: `ENGINE-ROW-KERNEL` (sprint key `engine-row-kernel`), which closes this entry by deleting the on-or-off drive: each enabled drive requests its [rated power](../../docs/design/multi-domain-simulation.md#drive-request) as a request lane of the existing source reservation and is debited its committed positive work as its source's `SourcePayment` ([drive ledger](../../docs/design/multi-domain-simulation.md#drive-ledger)), and makes every source's tick grant its power limit × dt at every cadence (coordinator decision 30 and coordinator decision 27's per-tick grant). `ENGINE-SUPPLY-DEMAND` (sprint key `engine-supply-drive-demand`) then owns the rest of EL-196's demand law: stores and routes (store-paid drives), unlimited sources, sharing across consumer kinds, declared standing demands and an exhausted source opening the route; it re-qualifies the Powered Gate and Motor supply cases, and EL-199 closes inside it.
  status: **resolved** by `ENGINE-ROW-KERNEL` (12 December 2026) for its part: the on-or-off drive is deleted; each enabled drive requests its rated power × dt as a lane of the source reservation and its committed positive work, the drive ledger's charge, is debited as its source's `SourcePayment` (`DriveLedgerGrantTests`, `DriveRequestSplitTests`). The rest of EL-196's demand law stays with `ENGINE-SUPPLY-DEMAND`, as above.

<a id="tensile-revolute-drive-creep"></a>
- source_spec: `_bmad-output/implementation-artifacts/spec-11-1a-motor.md` (found by the Story 11.1a load fixtures, 3 November 2026; scheduled by owner decision, 4 November 2026)
  status: **resolved** by the engine slice `engine-tensile-drive-coupling` ([spec](spec-engine-tensile-drive-coupling.md), 4 November 2026): the tensile row is rigid in relax, like contacts. Both rope cases below are restored in `MotorTests` with their recorded assertions unchanged, plus review guards (supply, rope engagement and the committed pose) and a new lift case, and pass; publication is recorded in that spec.
  summary: A rope (tensile span) could not hold a supplied revolute drive at rest. As first recorded, a Motor rotor tied by its rim to its own housing turned on at a steady 0.0082 rad/s per N·m of drive torque, and a supplied Motor at speed 0 holding a 1 kg Weight on a rim rope lifted it at +0.0075 rad/s. The diagnosis corrected both symptoms. The stall creep was a ledger artefact: the drive's committed travel and work grew (0.168 rad/s and about 2.8 J/s at 20 N·m), while the rotor's pose changed only 1.5e-4 rad/s. The speed-0 hold really slipped, in the load direction, while the ledger read the opposite sign.
  evidence: the two rope tests below failed on the real compiled Motor package in Story 11.1a and were removed from `MotorTests` by owner decision (4 November 2026), so that nothing failing is committed; their recipe is the acceptance below. Controls on the same appended-fixture path: the same span from the static housing holds a hanging 1 kg or 6.8 kg Weight with no drift over 3 s; a speed-0 tied rotor with no load does not move; the overloaded (back-driven) Motor passes; and a second Limited hinge appended between the rotor and a static Battery locks the supplied rotor exactly, with zero work (`MotorTests.ALockedMotorShaftDoesNoWork`). **Mechanism (established by the diagnosis):** the rope row kept its stabilisation softness γ (60 Hz, ζ = 10) in the relax pass, so relax converged to Jv = −γλ and committed a false lengthening velocity F·m_inv/(2ζω + hω²), independent of rope length and solve order. Positions integrate from the solve-pass velocity, but the hinge drive's travel and work ledgers sample the post-relax velocity, and the next substep starts from it. The same artefact committed Vy ≈ −1.25 mm/s on any load hanging at rest from a static anchor. The drive's velocity target was not the cause.
  destination: **owner decision, 4 November 2026: fix next**, as the engine slice `engine-tensile-drive-coupling` (immediately after 11.1a, ahead of `engine-revolute-drive-target`), generically in how tensile spans and hinge drives are solved together, with no element-specific code, before any part can tie a rope to a driven shaft. Story 11.1a proves its stall row against a locked hinge (`MotorTests.ALockedMotorShaftDoesNoWork`) and its speed-0 row on an unloaded shaft (`MotorTests.ASuppliedMotorAtSpeedZeroStaysAtRestWithNoWork`); the rope variants are this slice's acceptance.
  acceptance recipe (restore both as `MotorTests` cases on the real compiled Motor package, through the shared native harness, with the assertions unchanged):
  - **Common fixture.** Motor id 1 at (0, 4, 0), unrotated; Battery id 2 at (3, 4, 0), Enabled, wired Supply → PowerIn (`Electrical`). Rotor axial inertia I = 0.0225 kg·m², bearing friction τ_f = 0.05 N·m. The span is appended to the compiled scene before Construct (`harness.Command(Construct, construction) with { Scene = … }`), with fresh identities above `NextIdentity` (span id `NextIdentity`, route `NextIdentity + 1`, order 0, `Complete`), and the next identity raised by 2. Observe per tick: committed drive state `PhysicsGpuAbi.ReadRevoluteState(world, 0)` (supplied, travel, work) and the rotor spin about +Z. Energy slack is max(0.01 J, 3 % of ½·I·ω_t²).
  - **Stall against a rim rope.** Defaults (speed 6 rad/s, torque 20 N·m). Span from the rotor's rim point (0.3, 0, 0) in the rotor frame to the housing point (0.3, −1, 0.54) in the Motor frame, maximum length 1.001 m. The drive pulls the rim up into the rope. Advance 1.25 s; take the ticks from 0.25 s on as held. Expected: the shaft turns at most 0.01 rad over the held second and its travel stays below 0.02 rad at every held tick; the work grows over the held second by at most τ_d·|turn| + slack (120 J, τ_d·ω_t·1 s, is only the drive's power bound; a free rotor at the defaults pays 0.405 J of spin-up plus 0.3 W of bearing loss, so the slack is what separates a held shaft from a turning one); rotor kinetic energy ≤ work + slack and work ≤ τ_d·|ω_t|·t + slack at every tick. Measured on Story 11.1a's engine, as the drive's ledger read it: its travel grew at a steady 0.168 rad/s (0.0082 rad/s per N·m: 0.0038 at 0.5 N·m, 0.0164 at 2 N·m), and its work by about 2.8 J/s. The rotor's pose turned only about 1.5e-4 rad/s (see the corrected summary above).
  - **Speed 0 holding a rim load.** Speed 0, torque 20 N·m. A 1 kg Weight (id 3, `mass` 1) placed so that its tie (0, 0.5771·(0.136734·1 + 0.453070), 0) hangs 1.5 m below the rim point; span from the rotor rim point (0.3, 0, 0) to the Weight's tie, maximum length 1.5 m. The load torque m·g·r = 2.94 N·m lies between τ_f and τ_d. Advance 2 s. Expected, supplied: |travel| ≤ 0.01 rad and work ≤ 0.01 J at every tick. Control, the Battery unwired: the load turns the shaft past −0.5 rad within 2 s (it does, on the current engine). Measured on Story 11.1a's engine, supplied, as the drive's ledger read it: its travel grew at +0.0075 rad/s, against the load, passing 0.01 rad after about 0.6 s. The pose really slipped the other way, in the load's direction (see the corrected summary above).
  - **Controls that rule out the fixture** (keep them passing): the same appended span from the static housing to a hanging 1 kg or 6.8 kg Weight holds it with no drift over 3 s; a rim-tied rotor at speed 0 with no load does not move; the overloaded Motor (torque 1 N·m against the 2.94 N·m rim load, `AnOverloadedMotorIsBackDrivenAndAddsNoWorkWhileItIs`) passes; a Limited hinge appended between the rotor and the static Battery locks the supplied rotor exactly (`ALockedMotorShaftDoesNoWork`).
  - **Also re-run:** the overload case hangs its 1 kg Weight on a rim rope, so it depends on the same tensile ↔ drive coupling. It passes today because the load wins and the rope is never asked to hold the drive at rest; the slice re-runs it unchanged with the two rope cases.

<a id="typed-solver-pass"></a>
- source_spec: `_bmad-output/implementation-artifacts/spec-engine-tensile-drive-coupling.md` (review pass 1, 4 November 2026)
  summary: The tensile, prismatic and revolute solvers take the solve/relax pass as a `bool` (`TensileConstraintSolver.Solve(route, solvePass)`, `PrismaticConstraintSolver.SweepConstraints(joints, useBias)` and `RevoluteConstraintSolver.SweepConstraints(joints, useBias)`). Contacts take the typed `ContactPass`. Under the closed-sets-as-enums rule, one shared typed pass enum should serve every row.
  evidence: this predates `engine-tensile-drive-coupling`, which only renamed the tensile parameter from `bias` to `solvePass`. Behaviour is unaffected: each caller in `WorkshopPhysicsEngine` passes `true` in the solve sweeps and `false` in the relax sweeps.
  destination: `ENGINE-ROW-KERNEL`, which deletes the tensile, prismatic and revolute solvers and the contact sweep with their `bool` pass parameters and `ContactPass` (its *Deletes*), every row taking the one `SolverPass` enum (Push, Relax, PostBounce, Kick) of `Solve(view, pass)`, with no alias.
  status: **resolved** by `ENGINE-ROW-KERNEL` (12 December 2026), by deletion: the tensile, prismatic and revolute solvers, the contact sweep and `ContactPass` are gone, and every row takes the one `SolverPass` of `Solve(view, pass)`.

<a id="run-control-observation"></a>
- source_spec: `_bmad-output/implementation-artifacts/spec-engine-revolute-drive-target.md` (review pass 1, 4 November 2026)
  summary: The browser observation projects each source's committed enable (`WorkshopObservationProjection.Response`, `CommittedObservation.electrical[].enabled`) but not the committed hinge drive target that `WorkshopRead.DriveTargets` now carries. So the queued browser case for "speed during Run" (CAT-042) has no committed-state observation of the target.
  evidence: `engine-revolute-drive-target` (main `66da1ae7`) added the committed drive read to `WorkshopRead` and the wire, but no current consumer reads it from the browser observation. Native tests assert the committed target directly.
  destination: the post-catalogue browser E2E phase. With its first browser case for a run-time speed change, project the committed drive targets (owner and target) into the observation and its TS type, alongside the electrical enables.

<a id="first-committed-sample"></a>
- source_spec: `docs/planning/elements/CAT-003-balloon.md` section 3, open item O1 of visible-solid repair part C (`spec-elements-visible-solid-remainder-c.md`); owner decision 5, 22 November 2026
  summary: A presentation binding draws its zero-input value before the first committed sample. Each time a Balloon is constructed, and on every Reset, the envelope is drawn at the 0.0625 m dry radius with the neck at the centre, against a collider of 0.18 to 0.5 m, until the first committed sample arrives.
  evidence: CAT-003 section 3 ("A known gap part C records"); Batch M readiness item 14 (`docs/planning/elements/readiness/batch-m.md`). Conditional on part C's test: owner decision 5 records it as this named defect only if that test confirms the picture is momentary (the first sample arrives in Build without Run), and part C then proceeds.
  owner: `ENGINE-ONE-WAY-INSTALL` (sprint key `engine-one-way-install`, order 6 of the engine programme), which owns the first committed sample on construction and Reset ([engine stories index](../../docs/planning/elements/readiness/engine-stories-index.md), section 2). Acceptance: a presentation binding driven by committed state draws its first committed sample on construction and Reset, never a zero-input value; proved on two packages.
  result (part C, 26 November 2026; owner decision 5, outcome (b)): `BalloonArtTests.TheEnvelopeIsDrawnAtTheColliderRadiusInBuildModeAtRunStartAndAfterReset` (radius 0.18, 0.36 and 0.5 m) publishes the production evaluator's samples to the production client natively (`WorkshopActivationAnimationTests.NativeClient`) and applies what `BrowserWorkshopClient.TryDeclaredFrame` admits to a `PartRegistry` part: once the first declared sample arrives, the envelope is drawn at the compiled collider's radius within 0.1 mm in build mode without Run, at Run start and after Reset; directly after construction and after `ResetPhysicalVisuals`, before any sample, it asserts the 0.0625 m projection, so this repair changes those two assertions. The Animation worker's evaluation, sample encoding and applied-at stamping (`CuriousContraptions.Animation.Worker/Program.cs`, `Emit`) are replaced by the test, whose samples carry applied-at 0, so the client's applied-at gate always passes; those legs are proven by reading only, browser qualification pending. Queued browser case for the post-catalogue E2E phase: the envelope's radius on the first rendered frame after construction and after Reset.
  closed (ENGINE-ONE-WAY-INSTALL G5, 20 December 2026): an authored install (Configure, Reset) computes each committed-state binding's first committed sample from the Animation worker's own mapping (`IPresentationServices.CommittedSamples`), `BrowserWorkshopClient.FirstCommittedSamples` exposes it, and `MachineWorld` draws it in the continuation that installs Construct or Reset; followed bindings start at it and timed endpoint clips are seated at the end it selects. Proved on two packages by `OneWayInstallTests.InstalledBindingsDrawTheirFirstCommittedSample` (Balloon 0.18, 0.36 and 0.5 m; Battery `initial_charge` 1, 0.6 and boundary 0), with `AFollowStartsAtItsFirstCommittedSample` and `AnEndpointClipIsSeatedAtItsFirstCommittedSample`; BalloonArtTests' after-Reset 0.0625 m assertion is deleted, and its preview assertion now records D9. The browser case above stays queued.

<a id="airflow-receiver-self-shadowing"></a>
- source_spec: `spec-elements-visible-solid-remainder-b2.md` (capability probe, "Narrower, accepted"); `docs/planning/elements/CAT-064-tennis.md` section 3; audit `docs/planning/elements/readiness/audits/audit-visible-solid-B2.md` B5
  summary: An airflow receiver's own other colliders are not exempt from shadowing its airflow samples. A turned Tennis ball's seam (after part B2), like the Basketball's stripe today, can shadow one of its four samples, losing a quarter of a fan's push for that tick. Clear in the placed pose for axis-aligned streams.
  evidence: `CuriousContraptions.Simulation/WorkshopPhysicsEngine.Airflow.cs:151` (`AirflowLineClear` skips only the receiver's own collider slot). A receiver-side exemption is an abstraction and ABI change, so it is an engine slice, not a part change; part B2 does not build it.
  owner: the coordinator, who assigns it to an engine slice when a lesson needs a turned seamed ball under a stream; until then accepted as recorded. Part B2 records it here rather than adding a second entry.
  status: **withdrawn (23 November 2026).** Owner decision 24i prints the Tennis ball's seam flush with no collider, so part B2 adds no seam collider and no longer cites this entry, and nothing else does. The receiver behaviour itself is unchanged: the Baseball's band after its repair (`spec-repair-baseball-el-239.md`, decision 4) still shadows its own samples once turned; the coordinator re-raises it if a lesson depends on it. The Basketball's stripe no longer does: `basketball-seam-flush` (19 December 2026) prints it flush with no collider.

<a id="unread-electrical-node-ratings"></a>
- source_spec: Batch B readiness (`docs/planning/elements/readiness/batch-b.md`, gap 10 and coordinator decision 6); Batch C readiness E2; Batch J readiness item 10
  summary: The `ElectricalNodeDescriptor` ratings (`RatedVoltage`, `Resistance`, `Capacitance`, `MaxPower`) are dead declaration data in every supplied package: nothing in the engine, wire or runtime reads them, so a declared 50 W or 100 W node caps nothing.
  evidence: `CuriousContraptions.Bundle/BundleValidator.cs:885`–`:888` only checks them finite; the non-empty check is at `:879`; the oscillator check keys on the node row (`SignalBundleValidation.cs:167`). Required forward-only refactor (Batch B coordinator decision 6).
  owner: `ENGINE-SUPPLY-DEMAND` (sprint key `engine-supply-drive-demand`), which either defines the rated values as the consumer's standing demand or deletes the four fields (deleting the record also removes the `:867` check and re-keys the oscillator check to the declared `SupplyConsumerDescriptor`), with every package and test updated in the same change.
  status: **resolved (20 December 2026).** ENGINE-SUPPLY-DEMAND D6 deleted the record, the node checks and the node-row oscillator key in G1 (`247dcc0a`); the oscillator rule now keys on the declared `SupplyConsumerDescriptor`. A consumer's standing demand is D5's explicit `SupplyStandingDrawTarget` (G4), never a node rating. The element cards carry the resolved note.

<a id="energy-certificate-stop-reachability"></a>
- source_spec: `spec-test-quality-cleanup-b.md` (decision D7, coordinator under owner delegation, 19 December 2026); run log E2 of that contract
  summary: The exact solve's energy-certificate stop (a converged solve whose returned state breaks E(v) ≤ E(v*) + Σ λ·t ends by the stop rule) has been reached in no Run. `StoppedSolveTests.AnExactSolveThatBreaksTheEnergyCertificateEndsByTheStopRuleAndLaunchesNoPart` still replays the captured view `CuriousContraptions.tests/Fixtures/row-views/r2-tick414-step3-certificate.view` through `RowViewFixtureFile.cs`, the last captured view kept (a scope deviation accepted by D7).
  evidence: the fair moving scene (`RowKernelPerformanceFixtures.FairMovingScene`, 480 ticks): 12 stalls, 0 work-cap stops, 0 certificate stops. R2 for 840 ticks (4 minutes wall time): 96 stalls, 0 certificate stops, first stop at tick 474. The view was captured at R2's tick 414 before later engine changes. **31 December 2026, [ENGINE-LARGE-ISLAND](spec-engine-large-island.md):** the solver before it reached this stop in Runs: a pile of 256 mixed bodies (ticks 517 to 526) and two of four heaps of 120 balls. With the new ascent none of the measured Runs reaches it (the pile to tick 360, the heaps to 30 s, walls, machines). The captured view still does, and the same check decides from which loads the stop rule starts, which 3 solves of the balls needed. So the check, the stop and the view stay.
  owner: the engine kernel performance stories. That owner decides whether a certificate stop can be reached in a Run (then the case becomes that Run and the view and `RowViewFixtureFile.cs` are deleted) or the certificate stop is deleted from the solver (then the case and the view go with it).
<a id="redundant-fit-whole-scale-reachability"></a>
- source_spec: `spec-test-quality-cleanup-b.md` (review round 1, items 2 and 4; coordinator under owner delegation, 19 December 2026); run log E7 of that contract
  summary: two cases of the redundant-row fit stay on built views: `RedundantRowFitTests.AFitPastItsPushCapStandsUnscaledInRelax` (the whole-fit scale applies in Push only) and `RedundantRowFitTests.TheFitWeightsEachRowByItsInverseStiffness` (the fit's 1/K_rr weighting; its former zero-Jacobian row dropped as a duplicate of the coupling Run, narrow recheck N2). The whole-fit scale in Push is read in a Run, `RedundantRowFitTests.AFitPastItsFarJointsCapTurnsThePartNoFasterThanThatCap`.
  evidence: the only equality rows with a finite push cap are joint locks, whose Relax target is 0 (`JointRowAssembly.Lock` sets only the Push target; ratio rows and row-source records keep the table's infinite cap), so a Relax fit of capped rows is 0 and never passes a cap (`ExactRowSolver.ApplyFit`, `ExactRowSolver.cs:1168`; `IslandKernel.cs:206` gives the cap in Push only). A slider falling at 1 m/s onto its stop is stopped by Relax within a tick, more than v_push, but its stop row is one-sided and never enters the fit (`ExactRowSolver.ThroughEqualitiesOnly`). Every conflicting set the Runs build holds rows of equal K_rr (two joints of one body pair), so the weighting is not observable there.
  owner: the engine kernel stories. That owner decides whether a Run reaches a Relax fit past a cap, or a dependent set of unequal K_rr (then a Run replaces the case), or whether the Relax half of the rule is vacuous and leaves the design text (then its case goes with it).

<a id="kernel-branch-reachability"></a>
- source_spec: `spec-test-quality-cleanup-b.md` (group (c) staging and review round 1, item 6; coordinator under owner delegation, 19 December 2026); run log E6 and E7 of that contract
  summary: two kernel branches run in no Run, and their cases stay as built owner-delegated exceptions: `RowSourceIntake.Add`'s refusal of a `BudgetResolved` record with no bounded side (`RowSourceIntakeTests.ABudgetResolvedRecordWithNoBoundSideIsRefused`, 3 cases) and `RowTable.AddEntry`'s merge of a second entry for one body (`RowAssemblyTests.ASecondEntryForABodyIsAddedToItsOneEntry`; exception, coordinator ruling of 19 December 2026 on review round 1, item 6; the engine kernel stories decide whether the merge is deleted).
  evidence: the refusal: the only producer of a `BudgetResolved` record, `AirflowStep.CaptureRecord` (`AirflowStep.cs:107-117`), always names Upper or Lower, and Ω is clamped away from 0 (`RotaryAirflowLaw.cs:54`). The merge, every producer of a row's entries read: a revolute from a body to itself is refused at admission ("Invalid revolute declaration."); a contact between two colliders of one body is dropped (`WorkshopPhysicsEngine.Extrusions.cs:34`); a coupling sums its terms per body before it adds them (`CouplingRowAssembly.cs:42`); a rotary capture's record joins its hinge's rotor and base (`WorkshopPhysicsEngine.RowAirflow.cs:229-230`), two bodies because the revolute is admitted; a finite-work release joins its chamber's occupant and frame (`FiniteWorkAdmission.cs:109-111`), and the occupant is never the frame (`WorkshopPhysicsEngine.Chambers.cs:91` skips it).
  owner: the engine kernel stories. That owner decides for each branch whether a Run reaches it (then a Run replaces its case) or the branch is deleted (then its case goes with it).
  sub-slice C's exceptions (coordinator ruling 2 under owner delegation, 19 December 2026; [contract](spec-test-quality-cleanup-c.md), Spec Change Log), each labelled in its test with its no-Run reason, and the condition that turns it into a Run:
  - `DriveInRestitutionGroupTests.ADriveAndAKickInOneGroupKeepTheDrivesCapAndTheLaunchsTarget` (2 cases, both declaration orders): no Run reaches a release on a driven body, since a release's owner must be static ("Contact work requires a static owner, exact reservoir and a dynamic target.", `PhysicsDeclarations.cs:442`; `PhysicsGpuAbi.ContactWork.cs:68`). It becomes a Run if a release may ride a dynamic owner.
  - `FrictionBoundTests.AFrictionPatchExceedsMuTimesItsCommittedNormalOnlyOnItsFirstLoadedSubstepAndNeverItsStepOneNormal` (4 cases, on a Run's captured views): no Run reaches the step-1 normal, an impulse inside the substep's solve replaced by step 3's re-solve before anything is committed, nor a per-patch committed impulse on the two-rail seat. It becomes a Run if the solver reports per-patch committed impulses on an observable.
  - `RotaryCaptureRowTests.ACaptureWhoseTargetFlipsSignAtItsCapIsSolvedOnItsNewSide` (1 case): reached but not observable. A held rotor between two opposing store-fed jets whose stronger store empties mid-Run flips Ω's sign (`RotaryAirflowLaw.cs:54`) while the row is at its cap, but the failure, a non-finite solve discarding the island for one substep, has no Run observable: the solver diagnostics read counts work-cap stops, stalls and certificate stops, not discards (`SolverDiagnostics.cs:5-6`). It becomes that two-jet Run (the held rotor's reaction reversing, no island discarded over the Run, the reaction after the flip on the new side within its cap) once the diagnostics read reports discards.
  - Coordinator exception (coordinator ruling 3 under owner delegation, 19 December 2026; `engine-capture-reaction-exact-rating` decision D8, [contract](spec-engine-capture-reaction-exact-rating.md)): the store-payer branch of `BudgetResolver.Resolve` (a drive row's want and `B_share`, the `_wantSum`/`_demandSum` demand split, the store parts of `Delivers` and `Reserve`) is kept although no Run reaches it. The [drive ledger](../../docs/design/multi-domain-simulation.md#drive-ledger) states it as intended behaviour: in a store's reservation order, after the full shots and the airflow step's sources, "the store's other L4 budgeted rows reserve their shares of the balance left", split by demand, a drive's demand its rated power × h. No delivered element can stage it: `RevoluteDriveDeclaration` and `PrismaticDriveDeclaration` name no store, a drive row's consumers are only its grant lanes (`LedgerProvision.Assign`), and the only rows naming a store payer are the `FiniteWorkActuator` and `ContactWork` releases (`FiniteWorkAdmission.cs:114`, `ContactRowAssembly.cs:200`), which `Resolve` skips. It becomes a Run when the first element store-pays a drive (`ENGINE-SUPPLY-DEMAND`'s store-paid drive forms); its built cases and their history are in [#store-paid-drive-branch](#store-paid-drive-branch).

<a id="retention-contact-work-accounting"></a>
- source_spec: `spec-test-quality-cleanup-b.md` (group (c) staging, run log E6; recorded by the coordinator's direction, 19 December 2026); not investigated in that slice
  summary: a retained head stopping on a static launcher reports contact work of −12.75 J against a kinetic-energy change of −0.25 J. Retention credits a body's contact work as its window impulse times its mean velocity, `body.ContactWork += impulse · ½(WindowV + v)` (`WorkshopPhysicsEngine.Retention.cs:53`); the reading should track the head's kinetic-energy change.
  evidence: the retained-head rig of `PrismaticRetentionTests` (a 0.5 kg head on a retained prismatic slider) without its ram: the head slides down at 1 m/s into a static launcher box declaring contact work (target 2 m/s), reaches it at about tick 50 and stops (vy 0, ΔKE −0.25 J); the launcher's contact work releases as a Passive occurrence with no kick, also with the launcher material of `ContactWorkKickTests` (restitution 1, threshold 0.05). After the stop the retention reports the head's contact work as −12.75 J.
  owner: the successor of `engine-drive-source-settlement` in the engine queue; the coordinator triages.

## Owner-requested subtask — remove core warm-up (26 October 2026)

- **Outcome / owner:** `engine-remove-core-warmup`, assigned to the backlog coordinator for a fresh bounded Auto slice after the float-policy adoption. Owner direction: “remove the warmup out of the core code, it shouldnt be there”.
- **Scope:** remove `WorkshopPhysicsEngine.Warmup`, its call in `BrowserGpuTransport.Initialize`, the synthetic `WarmupScene`, and the dummy lifecycle in `Program.WarmupSimulation` / `WarmupInstallation`. Preserve genuine `Device.Prepare` and bootstrap behavior. Remove `FaultSite.Warmup`, its diagnostic mapping, the `.editorconfig` / `CSharpStaticGateTests` catch-all exemption and unused isolation-owner mapping. Update project entries and supersede the synthetic warm-up requirements in epics.md (C-Gate and Story 9A.21) and isolation audit row A9. No no-op API, compatibility alias or relocated dummy workload.
- **Acceptance:** initialization followed by the first real construction and tick works without synthetic simulation; fresh and reused engines preserve ordinary Reset/readmission behavior and typed body state. Retain meaningful controls and run affected native checks, one final full native round, normal hooks and exact-SHA publication. Browser qualification remains at its named later gate.
- **Test-hygiene dependency:** supersede the unpublished warm-up-preservation intent in `spec-test-warmup-semantic-replay`; reuse its useful semantic observations for ordinary engine reuse where applicable. Do not publish a test whose purpose is preserving the removed warm-up API. Record each deleted assertion's removed behavior or replacement coverage. Preserve solver warm-starting, which is ordinary cached-impulse simulation. Test setup variables and benchmark settling loops are not automatically in scope merely because they say “warmup”.
- **Status / next check:** warmup removal is published at `822317c99a08ec64ce2d7406090036d51c1c8fa2`; its existing [terminal receipt](spec-engine-remove-core-warmup.md#terminal-publication-receipt--26-october-2026) records the proof. Current work is the orientation retry after published support coverage, in TODO order. Browser qualification remains pending.

## Orientation retry after published support coverage — 27 October 2026

Support coverage `a98ef86c` and orientation levelling `bb35e8c4` are published; [orientation terminal receipt](spec-engine-orientation-levelling.md#terminal-publication-receipt--27-october-2026). The [owner-approved cap-block completion](spec-engine-cap-block-game-grade.md) is in progress. Only the invalid one-substep ratio is replaced with per-impact non-increasing mechanical energy including small/terminal impacts; all settling/no-toppling/Weight/energy limits remain. The whole-manifold warm-start correction fixes the scoped Weight defect. Earlier 50/10/0 and 51/9/0 results plus original signed/motion/contact traces remain historical evidence in the [previous attempt](spec-engine-cap-block-after-orientation.md). Independent review and compiler/full local verification pass: scoped1,425/0/0, full4,606/0/0. Normal hooks and exact-SHA publication remain required. See the current spec matrix receipt. Multi-collider dynamics, solid bumper cap and flush face markings remain before 9A.44B; browser/performance stay at named later gates.

## Derive new-package registration from declarations — implemented 21 November 2026

- source: 7–21 November 2026 BMAD process review; `docs/delivery-workflow.md#new-package-registration-check`.
- summary: adding an element package requires hand edits to the part registry expectations, bundle identity and port lists, catalogue and palette membership, workbench capacity, the coverage catalogue and `tools/E2eRunner/ImpactRules.cs` `ElementPackages`. Derive these from the package declarations and the bundle, or from one generated source, so a new package needs no table edit.
- evidence: every published element slice from 11.2a to 12.2 failed its first full local round on these tables; the slice records give first-round failure counts of 50 (11.2a), 138 (11.3), 80 (11.4b), 50 (12.1a), 68 (12.1b) and 53 (12.2). The registration check now catches them before handoff but does not remove the edits.
- outcome / owner: implemented by retained registration-derivation owner; declaration/bundle-derived membership and validated per-context impact mapping replace the hand tables. [Native spec](spec-registration-derivation.md) and run-log entry11 (`run-logs/spec-registration-derivation.md`) record registration730/0/0, full7246/0/0, independent review and final E9/scope. The scoped registration check remains required.
- correction, 21 November 2026: the summary above omitted four hand-edited lists, and the in-flight slice's owned scope does not include them: the test project's explicit compile list (`CuriousContraptions.tests/CuriousContraptions.tests.csproj`), the trim-analysis project list (`CuriousContraptions.tests/CSharpStaticGateTests.cs:703`), and the two placement switches (`CuriousContraptions.tests/PackageRuntimeParityTests.cs:599` and `:656`). The `Place` switch in `WorkbenchCapacityTests.cs` is in its scope. The omitted lists are queued as S2 and S3 below.

## Structural stories queued — 21 November 2026

Each is a ready story with outcome, acceptance and the files it removes from an element slice, in [delivery batches, section 5](../../docs/planning/invest/delivery-batches.md#5-structural-stories). S2 is delivered and S3, S5 and S5b implemented as noted below; S6 is closed (below); S4 has not started.

- S2: test project compile list becomes a glob. [Story](../../docs/planning/invest/delivery-batches.md#s2-test-project-compile-list-becomes-a-glob). Delivered by the slice recorded in `spec-s2-test-compile-glob.md` (21 November 2026).
- S3: derive the remaining per-package lists (trim-analysis project list, placement switches, family name pins, registry identity list, palette rows); the solution file keeps one guarded line per package (owner decision O1). [Story](../../docs/planning/invest/delivery-batches.md#s3-remaining-per-package-lists). Implemented by the slice recorded in `spec-s3-remaining-per-package-lists.md`; verified before its commit by the full local round and independent review. Residuals R2 to R5 are listed under "S3 residuals" below.
- S3 follow-up (R1): delete the literal `Parameters(id)` table and `EveryPackageDeclaresTheRuntimeParameterDefaultsAndBounds` after the conformance suite (S4) publishes. Source: S3 owner decision O2 (21 November 2026). Evidence: `CuriousContraptions.tests/PackageRuntimeParityTests.cs:105–127, 468–638` at baseline `0959e883`. Owner: the slice after S4.
- S4: one catalogue conformance suite over every package. [Story](../../docs/planning/invest/delivery-batches.md#s4-one-catalogue-conformance-suite).
- S5: generate the wire accessors in the build instead of committing them. [Story](../../docs/planning/invest/delivery-batches.md#s5-generate-the-wire-accessors-in-the-build). Implemented by the slice recorded in `spec-s5-generate-wire-accessors-in-build.md`; closed here.
- S5b: implemented in its slice (`spec-s5b-generate-typescript-wire-in-build.md`): the TypeScript wire accessors are generated in every Debug build of `CuriousContraptions.FlatBuffers` into the ignored `tools/e2e/.wire/`, and `flatbuffers` 25.2.10 is pinned. S5c-2 moved generation to Abstractions for all configurations and added strict TypeScript execution in the full local round. The browser-specific suites stay with post-catalogue E2E (owner: the coordinator). Original entry: queued: generate the TypeScript wire module in the build (S5b), straight after S5 and before the engine programme (owner decision 24h). Since 5 November (`git log --since=2026-11-05 --numstat` at `8d1d68aa`) `tools/e2e/workshop-wire.ts` changed in 13 commits, +4,161/−689, against 13 commits, +2,363/−749, for the now-deleted C# file (S5 owner decision O4). Owner: the coordinator. Gate: S5 published; its contract (`spec-s5b-generate-typescript-wire-in-build.md`) passes its re-audit at dispatch. [Story](../../docs/planning/invest/delivery-batches.md#s5b-generate-the-typescript-wire-accessors-in-the-build).
- S5b residual BH2 (coordinator decision B, 25 November 2026) closed in S5c-2: the required native harness executes generated TypeScript, the exact `flatbuffers` 25.2.10 pin lives in the root manifest and lock, and the redundant browser manifest and lock are deleted. Evidence: [contract](spec-s5c-2-wire-conformance-and-root-pin.md) and run log (`run-logs/spec-s5c-2-wire-conformance-and-root-pin.md`), S12. `ENGINE-WIRE-ABI` (8a) retains the non-FlatBuffers boundary layouts.
- S5b review pass 3, BH3-4 and S5c-1 BH1-1: S5c-3 replaces the stale hand snapshot layout and deleted-file listing tests with generated decoded projections and builds the save fixture with a puzzle string ID and assistance vector. The browser-deferred snapshot unit suite previously failed 23 of 24 cases. S5c-3 checks the helper and fixture types with the pinned compiler. Retry: execute the snapshot unit suite after the named catalogue is complete. Owner: post-catalogue E2E coordinator. [S5c-3 contract](spec-s5c-3-remove-hand-schema-restatements.md)
- CAT-005 cadence downshift: S5c-3 retires the scene-less mock ConfigureCadence command. The current command needs the production compile-to-command path. Native coverage is `WorkshopActivationAnimationTests.DeclaredCadenceBoundaryRestartsOrdinalsAndRejectsReplay` and `WorkshopWireFlatBuffersTests.Command_ConfigureCadence_RoundTrips`. Retry: exercise the real same-world cadence command and Battery presentation in Chrome during post-catalogue E2E. Owner: post-catalogue E2E coordinator. [S5c-3 contract](spec-s5c-3-remove-hand-schema-restatements.md)
- S5c-1 residuals H-S3, A6-1 and P5-5 (26 November 2026) closed in S5c-2. The two TypeScript consumers share generated root IDs and frame checks, the runner uses read-only admission in place of the schema record, and the schema and README state the authoring closure. Evidence: [contract](spec-s5c-2-wire-conformance-and-root-pin.md) and run log (`run-logs/spec-s5c-2-wire-conformance-and-root-pin.md`), S3, S12 and A6-1. H-S2 source repair and browser qualification are tracked with BH3-4 above.
- S5c-2 review VG3-3: add a populated TypeScript airflow response fixture during the applicable post-catalogue E2E qualification. The additional fixture is outside the affected repair; the selected-field matrix and native airflow codec proof cover the current contract. Source: [contract](spec-s5c-2-wire-conformance-and-root-pin.md) and run log (`run-logs/spec-s5c-2-wire-conformance-and-root-pin.md`), E14 and the spec's deferral. Owner: post-catalogue E2E coordinator.
- E2E runner process lifecycle (closed by `spec-e2e-runner-process-lifecycle.md`, lane 3, owner decisions 24r and 24s; original S5b deferral of 25 November 2026, coordinator decision B). S5b reverted its runner process-handling changes of review passes 12 to 17 to `77e2b6aa`, and this slice delivered one unified process-lifecycle model (`ChildProcess`, `ProcessLifecycle`, `OutputSink`, `ProcessTable`, `ProcessSampler`, `SuiteProcess`, `PreviewHost`, `Scheduler`), typed refusals (`RunnerError`), deterministic fake-process/table tests, and owner decision 24s (`BundleManifest.CheckServedAsync` under one shared deadline, `IncompleteReason.PreviewNotResponding`, injectable `RunDependencies.HttpTimeout`). Browser qualification of the runner stays in `BrowserDeferral.cs` until the post-catalogue E2E phase.
- S5 residual — closed 25 November 2026 within S5: every provisioning run now sweeps `flatc.*.tmp` files older than 60 minutes from the compiler cache (S5 run log E20; test `WorkshopWireBuildTests.ALeftoverTemporaryFileInTheCompilerCacheIsSweptWhenStaleAndNeverRun`). Original entry (review pass 3, ECH3-1; deferred under the loop protocol's Re-review scope): a build killed outright between placing `flatc.<guid>.tmp` in the compiler cache and renaming it to `flatc` leaves that temporary file behind; a failed build deletes its own through `DeleteFlatcTemporary`. Evidence: `CuriousContraptions.FlatBuffers/CuriousContraptions.FlatBuffers.csproj` (`ProvisionFlatBuffersCompiler`, `OnError`), run log E13. Harm: one orphaned file of a few megabytes per killed cold-cache download; the cache path itself is never partial. Owner: the coordinator; decide with S5b, which reuses the provisioning target, whether a later provisioning run removes stale temporary files.
- S6: closed (S6g, `848874a6`, 20 December 2026). Every per-capability enum chain of the inventory is a table with a test that every value has a route, from the first S6 slice to S6g, and S6g's closing inventory classifies every remaining site (S6g run log E9). Timing is recorded and non-gating: S6e's AC4 and S6f's box–plane allocation are deferred to `ENGINE-TICK-ALLOCATION`. [Story](../../docs/planning/invest/delivery-batches.md#s6-table-driven-capability-plumbing).
- S8: lesson fixtures for any admitted package. [Story](../../docs/planning/invest/delivery-batches.md#s8-lesson-fixtures-for-any-admitted-package). Defined 23 November 2026; waits for the engine programme (owner decision 22).

## S3 residuals — 24 November 2026

Source for each: the S3 slice (`spec-s3-remaining-per-package-lists.md`, "What this removes, and what catches the failure afterwards"); line numbers at baseline `0959e883`.

- R2: the identity branch in `PackageRuntimeParityTests.EveryDerivedCompiledLaneIsItsF32ClosedForm` is an analytic inertia oracle needed only by a package whose declared mass model is not its first collider's primitive (today the Windmill); another such package adds its own branch. Evidence: `CuriousContraptions.tests/PackageRuntimeParityTests.cs:294`. Owner: S4, whose conformance suite runs per package.
- R3: nothing forces a new slider package, or an existing package that gains a slider declaration, to add authored joint literals; the four delivered sliders keep their literal rows, which fail when one of their joint values changes, and the rows' count pin is removed. Declared-against-compiled parity still runs for every slider (`EverySliderPackageDeclaresTheCompiledPrismaticJointAndMovingBody`). Evidence: `CuriousContraptions.tests/PackageRuntimeParityTests.cs:386–403`. Owner: S4; until then such a slice authors that package's joint literals in its own tests.
- R4: a deliberate change of a declared `PaletteOrder` or `Category` needs no second edit in `WorkshopIntegrationHarnessTests.NativePaletteGroupsDeclaredCategoriesAndPreservesTheirDisplayOrder`, whose rows now derive from the declarations. Evidence: `CuriousContraptions.tests/WorkshopIntegrationHarnessTests.cs:691–700`. Owner: accepted in the S3 contract; the declaration diff is the review point.
- R5: two payload-membership changes are not caught: a package that is not a payload changing its declared `Payload` policy to `CaptureTarget`, and a future payload package. `EveryPayloadPackageCompilesItsDeclaredMaterial` iterates whatever is declared, and `PartRegistryTests.cs:51–53` checks only that the declaration and its bundle entry agree. Every delivered payload keeps a literal expectation: Ball and Bowling at `WorkshopBowlingTests.cs:30`, Tennis through the `FanGuidanceTests` capture scenarios, and Baseball and Balloon in `BaseballTests` and `BalloonTests`. Evidence: `CuriousContraptions.tests/PackageRuntimeParityTests.cs:149` at baseline. Owner: S4, whose conformance suite runs per package.
- R6 (review pass 3, deferred under the loop protocol's Re-review scope): the registration-check filter in `docs/delivery-workflow.md:67` selects no `SolutionMembershipTests` although the paragraph above it names `SolutionMembershipTests.TheSolutionContainsEveryPackageTheDomainAbstractionsAndTheGenerator` among the checks to run before handoff. The full local round runs it, and `CSharpStaticGateTests.TheSolutionListsEveryCSharpProject`, which the filter selects, also fails on a missing solution line. Owner: the next slice that edits the registration check; fix by adding the class to the filter (and its measured count) or by rewording the sentence. Closed by the policy-tool fixes slice (lane 4, `spec-policy-tool-fixes.md`, Spec Change Log 3): `SolutionMembershipTests` added to the registration filter and the count sentence after it restated to 809, measured on `52c2c643` (`docs/delivery-workflow.md#new-package-registration-check`).
- R7 (review pass 4, deferred under the loop protocol's Re-review scope): the registration-check triggers in `_bmad/custom/bmad-loop-protocol.md:181` (handoff item 3) and `_bmad/custom/role-cards.md:36` (Implementation owner card) name only an added or renamed package, port, parameter, wire field, test file or tool. A slice that only makes an existing package a capture-target payload or gives it a slider declaration is therefore not routed to the registration-check paragraph of `docs/delivery-workflow.md`, which states that slice's obligation (residuals R3 and R5); the paragraph's own trigger (`docs/delivery-workflow.md:64`) keeps its baseline wording too, because the registration checks do not cover those cases (a widening tried at S3 review pass 4 was reverted at pass 5). Owner: the next policy change to `_bmad/custom`; fix by adding to the Implementation owner card (and the protocol's handoff list) a pointer from a slice that adds a slider declaration or makes a package a capture-target payload to the paragraph's slider and payload obligations, without routing that slice to the registration checks, which do not cover those cases (corrected at S3 review pass 6, EFE6-F1). Closed by the policy-tool fixes slice (lane 4, `spec-policy-tool-fixes.md`, Spec Change Log 3): one sentence pointing such a slice to the paragraph's slider and payload obligations, and saying the registration checks do not cover them, added to "Before handoff" item 3 of the Implementation owner card (`_bmad/custom/role-cards.md`) and to item 3 of the protocol's "Handoff order and first-pass checks" (`_bmad/custom/bmad-loop-protocol.md`); the paragraph's own trigger (`docs/delivery-workflow.md#new-package-registration-check`) is unchanged.

## Staged-source rule residual — 21 November 2026

- source: the S2 slice (`spec-s2-test-compile-glob.md`, Spec Change Log entry 3 (a) and review passes 3 to 5).
- summary: the test project compiles every C# file directly in its directory, and the pre-commit policy tool refuses a new C# file that is not staged only when the commit stages a path with a scanned extension or one of `.csproj`, `.props`, `.targets`, `.slnx`, `.sln`, `.rsp`, `.editorconfig`, `.json`, `.tscn`. A wholly untracked new C# file in a commit that stages none of those extensions is not caught by the hook: it is compiled and run locally and is absent from the commit. The same slice removed the build's refusal of a deleted or lost test file; no standing check replaces it.
- evidence: harness case "an untracked C# file passes when only documents are staged" in `tools/anvil/VerifyPolicy.cs` (the pass is by design, so that a checkout holding another session's untracked files can commit documents); run log `run-logs/spec-s2-test-compile-glob.md` E18.
- owner: the committer of each slice, through the handoff's `git status` check and the Final diff scope check; a deleted test file is caught as a deleted path in the diff under the AGENTS.md deletion rule. No repair slice is queued; raise one if either control misses a file.

### Deferred from the S2 review (pass 6, Re-review scope) — 21 November 2026

Each is outside the pass-6 repair and breaks no rule, required-now criterion or behaviour. Source for all four: `spec-s2-test-compile-glob.md`, Review Triage Log pass 6, and its frontmatter `deferred:` list.

- EC3, amending a source commit. summary: `git commit --amend` with nothing newly staged shows no staged change, so the staged-source rule does not treat it as staging source and an untracked new C# file is not refused. evidence: the rule's trigger query is `git diff --cached` against HEAD (`tools/anvil/CheckStagedTests.cs`, `GitQuery.StagedInAnyStatus`); no case covers an amend. owner: the committer, through the same `git status` and Final diff scope controls as the residual above; no slice queued.
- EC4, a merge commit made through the hook. summary: a merge counts merged-in source as staged, so an unrelated untracked C# file in the checkout refuses the merge commit. evidence: the same trigger query lists every path the merge brings in; no case covers a merge. owner: the committer (stage or move the file, as the message says); no slice queued.
- BH10, hand-copied counts. summary: the check counts in `tools/anvil/README.md` and `TODO.md` are copied from a run and can drift from the harness, whose own total is computed. evidence: `tools/anvil/README.md` "Verified on" paragraph; the harness prints `Policy fixtures: Passed: N`. owner: whoever next changes a file under `tools/anvil/` restates them from that run; no slice queued. Closed by the policy-tool fixes slice (`spec-policy-tool-fixes.md`, F17): both restated from its harness run.
- EFE-o2, pre-existing pass cases assert exit 0 only. summary: the skip-fixture Allow cases and the "empty index" case in the no-argument harness, unchanged from main, require only a zero exit. evidence: `tools/anvil/VerifyPolicy.cs`, the fixture loop and the "empty index" check. owner: the next slice that changes the skip check; no slice queued. Closed by the policy-tool fixes slice (F18): an Allow fixture also requires its `Anvil snapshot` line and the scanner's JSON report, and the empty index the self-check line and no snapshot line.

### Deferred candidates from the S2 review (pass 7) — 21 November 2026

- source: `spec-s2-test-compile-glob.md`, Review Triage Log pass 7 ("deferred candidates") and its frontmatter `deferred:` list. Each is outside the pass-7 repair and breaks no rule, required-now criterion or behaviour.
- summary: five small gaps in the policy tool and its harness. The JavaScript and TypeScript scanned kinds other than `.ts` (`.js`, `.mjs`, `.cjs`, `.jsx`, `.tsx`) have no skip-content fixture. No case runs the tool from a subdirectory of the repository. The `SourceKind` values in the tool's scanned table are never read. The harness-requirement sentence is repeated in three documents. Stray editor or operating-system files matching `*.cs` in the test project directory would be compiled by the glob (carried from pass 1).
- evidence: `tools/anvil/fixtures.json` (sources are `CSharp` and `TypeScript` only); `tools/anvil/VerifyPolicy.cs` (every case runs at the disposable repository's top level); `tools/anvil/CheckStagedTests.cs`, `SourcePaths.Scanned`; `docs/delivery-workflow.md`, `_bmad/custom/bmad-loop-protocol.md` handoff item 2 and `tools/anvil/README.md`; `CuriousContraptions.tests/CuriousContraptions.tests.csproj`, `<Compile Include="*.cs" />`.
- owner: whoever next changes a file under `tools/anvil/` takes the first four; the stray-file case is covered for commits by the staged-source rule and otherwise by the committer's `git status`. No slice queued.
- closed: the first four by the policy-tool fixes slice (`spec-policy-tool-fixes.md`, F13–F16): a skip fixture in each of a `.js`, `.mjs`, `.cjs`, `.jsx` and `.tsx` file; a case with the hook run from a subdirectory; `SourceKind` deleted; the harness rule stated once, at `docs/delivery-workflow.md#policy-tool-harness`. The stray-file case is not taken; its owner above is unchanged.

### Deferred candidates from the S2 review (pass 8) — 22 November 2026

- source: `spec-s2-test-compile-glob.md`, Review Triage Log pass 8 ("deferred candidates") and its frontmatter `deferred:` list. Each is outside the pass-8 repair and breaks no rule, required-now criterion or behaviour.
- summary: eight small items. Harness children clear `GIT_DIR`, `GIT_WORK_TREE` and `GIT_INDEX_FILE` but not other inherited git variables or the user's git configuration. The no-git case is not exercised where `dotnet` is a wrapper script and `/bin` holds git. No case stages a non-scanned trigger extension in upper case. No staged-source refusal is made through a real `git commit` (the real-commit case covers the skip rule). The gitlink refusal names the path but not git's own text. The registration filter in `docs/delivery-workflow.md` selects 767 tests where main's practice (two more classes, from the Baseball slice) selects 798. The role card's handoff list lacks the policy-tool harness item. The contract's Code Map names the policy edits by old line numbers.
- evidence: `tools/anvil/VerifyPolicy.cs` (`Harness.Execute`, `PathWithoutGit`, the written cases and the real-commit check); `tools/anvil/CheckStagedTests.cs` (the gitlink refusal in `SkipScan`); run log `run-logs/spec-s2-test-compile-glob.md` E21 (767 and 798); `_bmad/custom/role-cards.md` "Before handoff"; `spec-s2-test-compile-glob.md` Code Map.
- owner: whoever next changes a file under `tools/anvil/` takes the five harness and tool items; the coordinator takes the registration filter and the role card in the next policy change; the Code Map line numbers are history and need no action. No slice queued.
- added at review pass 9 (same source and owner as the harness items): the cleanup-failure paths of the harness have no case; a passed-count line prints before a non-zero exit on cleanup failure; the cleanup result has two shapes (a flag at the top level, a list in the unusable-git cases); run log E22 cites `candidate13-build.log` and `maintainability-gate-13.log` for the blocked attempt, and both were later overwritten by the successful runs.
- closed by the policy-tool fixes slice (`spec-policy-tool-fixes.md`, F1–F7, F9–F11): harness children lose every `GIT_*` variable and read no system, user or XDG git configuration, with a check that seeds them; the no-git case links the `dotnet` of the runtime the harness runs on and runs the hook with `/bin/sh`; a staged `APP.CSPROJ` case; a staged-source refusal through a real commit; the gitlink refusal carries git's error; the registration filter adds `CurrentCapabilityInputsTests` and `WorkshopIntegrationStartupTests` (798 tests on `5f1c4d4a`); the role card lists the harness item; and, from the pass-9 addendum, a cleanup-failure case, the passed count printed only after cleanup, and one cleanup shape (`Harness.RemoveAll`). The Code Map line numbers (F8) and run log E22 (F12) are history and are not edited.

### Cause unknown, from the S2 close note — 21 November 2026

- A refused maintainability-gate run. source: S2 slice, run log E18. summary: one `VerifyPolicy.cs --maintainability` run was refused when MSBuild worker nodes exited prematurely during its playtest build (`MSB4166`), with no compiler error and no failure file; the retry passed on the same sources. Other sessions were building on the machine. evidence: `.tools/s2-evidence/maintainability-gate-8.log` in the slice's worktree (not committed; quoted in run log E18) and the passing `maintainability-gate-8b.log`. owner: coordinator; investigate if it recurs, and until then repeat a refused run once and remake the capture builds, as the protocol says.
- Listed test names against round results. source: S2 slice, run logs E10 and E17. summary: `dotnet test --list-tests` with the deferral filter lists 7,042 names where the full round reports 7,246 results (7,028 against 7,232 before main's registration slice); the difference of 204 is the same for main's explicit list and for the glob, and was not investigated. evidence: run log E17 (`main-list-tests.txt`, `merged-list-tests.txt`, `full-round-7.log`). owner: coordinator; relevant only to how a slice states a baseline total, so compare names with names and totals with totals.

### Carry-forward, from the visible-solid part A close note — 24 November 2026

- Stale test-line citations in draft contracts. source: visible-solid part A, run log E9 and the Final diff scope check. summary: part A's test edits moved lines of `VisibleSolidColliderTests.cs` (cited as `:241`, `:249`, `:162`, `:194`, `:195`, `:279`, `:294`) and `BalloonTests.cs` (`:151`, `:152`); the draft contracts for parts B, B2 and C and `spec-engine-art-solidity.md` and `spec-s3-remaining-per-package-lists.md` still cite the baseline lines (the 107 element documents were refreshed in part A). evidence: run log E9. owner: each of those slices; they re-read every cited line at dispatch on their own baseline.
- The Balloon carrier balances exactly on the Rope anchor's eye. source: visible-solid part A, run log E6. summary: in `BalloonTests.AConnectedEnvelopeRupturesAndEmptiesWithoutMovingItsDeclaredTie` the emptied carrier rests balanced on the upright hoop's top, an exact-symmetry equilibrium; the test therefore asserts only a loose upper bound, and no test pins a rope-tied carrier meeting the eye. evidence: `.tools/visible-solid-remainder-a-evidence/balloon-probe.txt` (not committed; quoted in E6). owner: the Balloon's next slice; add an offset scene if a rope-tied carrier meeting the eye becomes a lesson.

### Carry-forward, from visible-solid part B — 25 November 2026

- Scene-extractor refusals: per-branch tests and node names in messages. source: visible-solid part B, review pass 4 (BH4-3, BH4-5, VG4-1 to VG4-5; run-log E14), deferred under Re-review scope (outside the pass 3 repair; no current content affected; coordinator decision 3 limited tests to one generator case per code). summary: several refusal branches of `tools/BundleElements/SceneGeometryExtractor.cs` that the decision 3 and 4 repairs did not touch have no test of their own (a nonuniform sphere proxy, a non-unit quaternion, a value without parentheses, a proxy with no `shape` or `mesh` key), and many refusal messages name no node or value. The ownership branches and data-collider cases of run-log E14's list are tested or deleted since (E17, E19). evidence: run-log E14, E20. owner: the next slice that changes the scene extractor (`ENGINE-ART-SOLIDITY` plans to), which adds a case per branch it touches and names the node in each message it touches. Added by DOC-ENGINE-STATUS VG-1 (run log E36): `docs/design/element-packages-and-bundles.md:52` states the proxy selection rule but not `BakeProxy`'s refusal of a `col_`-named node that is not a `CollisionShape3D` or `MeshInstance3D` (`SceneGeometryExtractor.cs:102-106`). The same owner states it when it next touches the extractor.
- Malformed scene text that no shipped scene contains, routed to `ENGINE-ART-SOLIDITY` by coordinator decision 8 (run-log E22, E24, E25). Each, by name: (E23 risk, EFE8-5) a hand-written multi-line value whose later line looks like a section header (`metadata/x = [[1],` then `[2]]`) is read as a new section, so the node's later keys attach to it and a proxy can bake at its default pose without a refusal; (ECH8-1) a key with spaces before ` = ` (`position  = …`) is stored with a trailing space and never read; (ECH8-2) a multi-line value whose later lines look like `k = v` is truncated without a refusal; (ECH8-3) a section header of unknown kind (`[nod …]`) drops the node silently; (ECH8-4, FO8-4) a node stating both `transform` and `position`, `rotation`, `quaternion` or `scale` keeps the transform silently; (ECH8-5) a locator's unreadable pose line that fails `Parse` is refused without naming the locator; (VG8-1) the locator check's `OutOfRange` and `NonFinite` pose refusals have no test through `PortLocatorTests`. evidence: run-log E25; no shipped `elements/*/*.tscn` line matches any of them (scanned in passes 7 and 8). owner: `ENGINE-ART-SOLIDITY`, which refuses each as `MalformedScene` (or tests the code) when it next changes the extractor.
- Delete the declaration `Colliders` member and its bundle copy (sequenced repair, not an open deferral). source: visible-solid part B, review pass 7 (EFE7-1, confirmed by the Element-Free auditor as a retained superseded member, E5 and D5; contested by the Forward-Only auditor, the designated gate, which accepts it as a typed refusal); coordinator decision 6, 25 November 2026 (run-log E22). summary: after decision 4 every non-empty `IPuzzleElementDeclaration.Colliders` is refused at bake with `SceneColliderOwnership`, so the member has no admissible value; all 45 declarations state `Colliders => []`. evidence: `CuriousContraptions.Abstractions/IPuzzleElementDeclaration.cs:11`, `CuriousContraptions.Bundle/BundleSchema.cs:22`, run-log E21. owner and sequence: lane 1's next slice, immediately after part B and before part B2 (forward-only, mechanical: the 45 declarations, `IPuzzleElementDeclaration.cs`, `BundleSchema.cs`); the coordinator dispatches it. Scope found at review pass 8 (FO8-1, FO8-2; run-log E25): the same refusal covers the declared slider and hinge `MovingBody.Colliders` (`MechanicalContractValues.cs:76–77`, `:124–125`; set to `[]` by Clutch, ImpactLever, Conveyor, Motor and Springboard), whose records also carry the baked colliders, so the slice splits the declared moving body from the baked one; and `SceneBodies` can move onto `IPuzzleElementDeclaration`, deleting the generator's non-`ISceneGeometryElement` refusal and both type tests. Closed by the delete-declaration-colliders slice (`spec-delete-declaration-colliders.md`, rulings 1 to 4): the declaration member, the moving bodies' collider slots, the data-collider and no-scene-bodies refusals and their three tests are deleted; `IPuzzleElementDeclaration` extends `ISceneGeometryElement`; the bake writes each moving body's colliders into `MechanicalPayload.MovingBodyColliders`, whose count the validator refuses as `SceneColliderOwnership`.
- Whether KHR and compile-time extraction stay planned collider sources. source: visible-solid part B, review passes 6 and 7 (FO6-6, FO7-1; run-log E20, E21); coordinator decision 7, 25 November 2026 (run-log E22). summary: `docs/design/visual-and-ux-design.md:94`, `:107` say `KHR_physics_rigid_bodies` is planned, not admitted. `_bmad-output/planning-artifacts/prd.md:198–199` (`:196–197` before the DOC-ENGINE-STATUS §3.8 note), `_bmad-output/planning-artifacts/epics.md:940`, `:3237` and `docs/planning/invest/decisions.md:140`, `:148` still plan KHR and compile-time extraction in `WorkshopPhysicsCompiler` as collider sources, while `docs/design/element-packages-and-bundles.md:32-36` makes the build-time bundle the compiler's only collider source. Planned product scope is unchanged until that ruling. Updated by DOC-ENGINE-STATUS VG-1 (coordinator rulings, 26 November 2026; run log E34–E36):
  - **Format repaired, not deferred.** The glTF decision in `docs/planning/invest/decisions.md` (`decision-gltf-element-assets`, `:119-154`) adopted `.glb`. Its status line `:122` now marks it superseded for format by the 18 October owner decision for element `.tscn` scenes (`epics.md:538`, `:933`). The same line states that its compile-time extraction, its `col_capsule`/`col_hull` proxies and its `.tres` catalogue are not current. `:143` names `ui/WorkshopArtwork.cs`, and `engine.md:179`, `:202`, `:206`, `:208`, `:211-213` and `:279` say `.tscn`. One-line amendment notes, dated 26 November 2026, were added on existing lines in `epics.md`:
    - `.tscn` and `.tres` notes on Story 6.5b, the CAT-048 dependency and LEGACY-0d;
    - a `.tscn` note on Story 6.5f;
    - a `.tres` sentence on the 18 October notes of 6.5d and 6.5e.

    PRD §3.8 got a separate note paragraph. Each note gives the retired clause an explicit reading.
  - **Compile-time extraction qualified.** It is marked not current, awaiting this owner, in place at `engine.md:179`, `:202` and `:211`, and at `vertical-delivery.md:187`. `engine.md:179` and `:202` say KHR is planned, not admitted today.
  - **Also left to this owner,** under the coordinator's hard cap:
    - the `engine.md:200` heading slug `gltf-asset-collider-extraction`;
    - the status of the workbench support plane collider, built from C# constants in `engine/gpu/WorkshopPhysicsCompiler.cs:95-103`. Is it the one declared environment collider, or legacy to delete? (`docs/design/element-packages-and-bundles.md:32-36` consolidates the moved `docs/engine-contracts.md:92` and `docs/general-engine-design.md:110` "only collider source" vs "only element collider source" phrasing);
    - `prd.md:196–197`, which lists the refused `col_capsule` and `col_hull` as proxies;
    - `prd.md:252` and `:260` (§4), which present the retired `.tres` catalogue and `PartRegistry.Discover()` as current.
  - **Still deferred here:** whether KHR and compile-time extraction stay planned.

  owner: the `ENGINE-CORE-2d` replanning, which decides whether they stay planned capabilities and aligns these documents.
- 6.5f design questions inside its unchanged acceptance. source: DOC-ENGINE-STATUS VG-1 final re-review; coordinator ruling, 26 November 2026 (run log E35).
  - **Acceptance.** `vertical-delivery.md:190` carries the source story's deletion and grep clauses (`epics.md:1004`, `:1006`): `ui/WorkshopArtwork.cs` (renamed from `engine/PartArt.cs` at `8f682f84`) is deleted, and a grep finds 0 occurrences of `PartArt` or `WorkshopPartKind` across all active C# source files. It also carries the story's aim that no procedural mesh building routine remains in C# (`:998-999`). The row did not carry the story's part-kind-branch clause (`:1005`) or its `anvil check` clause (`:1007`) before this slice either; story planning restores them.
  - **Open design questions for the story:**
    - what replaces the procedural geometry still drawn in C#: the workbench base, deck and studs (`ui/Workshop.cs:171-176`), wire segments and knots between player-chosen points (`ui/WorkshopConnections.cs:275-289`), placement-shadow dashes (`ui/PlacementShadows.cs:77`), the selection and snap rings (`engine/MachinePart.cs:139`, `ui/WorkshopGuidance.cs:285`), and the rotation gizmo (`ui/RotationGizmo.cs`);
    - the workbench coordinate table (`engine/Workbench.cs:11-14`);
    - the acceptance's check method;
    - whether the grep (`:1006`) remains a meaningful check, given that the rename already meets it in C# source;
    - the deletion's double owner, LEGACY-0 (`decisions.md:143`, `:153`; `vertical-delivery.md:197`) against 6.5f;
    - `engine.md:31`, which still says `engine/PartArt.cs`.
  - **Pointer, not an edit.** The Chrome E2E acceptance in rows 6.5b–6.5f (`vertical-delivery.md:186-190`) is governed by the AGENTS.md browser exception until the post-catalogue E2E phase.

  owner: 6.5f (LEGACY-PARTART-PURGE) story planning.
- Stale "until S3" hand-list citations in element specs. source: DOC-ENGINE-STATUS publication SnapshotApproval, 26 November 2026 (run log E42, E43). summary:
  - 91 lines in `docs/planning/elements/` still say that "until S3" an element adds entries to the hand lists in `CSharpStaticGateTests.cs` and `PackageRuntimeParityTests.cs`, citing line numbers.
  - S3 (`e57c225b`, published as `3a80c6a8`) replaced those lists with derived membership: one guarded `CuriousContraptions.slnx` line per package. The citations no longer land.
  - None of the lines was changed by this slice. `EL-069-moving-bucket.md:186`, which the slice did change, is repaired in E42.
  - Selector: `git grep -n "until S3" -- docs/`.

  owner: the coordinator routes it to the next documents-cleanup slice, or to the slice that next edits those element specs, which states one guarded solution line per package as E42 does.
- Element-spec sentences that relied on DOC claims this slice corrected. source: DOC-ENGINE-STATUS publication SnapshotApproval B3 (run log E43). summary: the line citations into `docs/design/physics-core-and-soa.md` (formerly `docs/gpu-f32-physics.md`, remapped at E43) were updated, but these citing sentences still describe the old DOC text.
  - `CAT-004-basket.md:51` and `EL-192-receiving-basket.md:55` say residence is sampled at each substep endpoint; `docs/design/physics-core-and-soa.md:117` (§4) now says once per tick. Resolved by ENGINE-SENSOR-VOLUMES (21 December 2026): residence is evaluated in L8 at every substep endpoint and passage on every substep segment, and §4 step 8 (`physics-core-and-soa.md:119`) names substep-endpoint sensors, so the two element sentences hold.
  - `EL-169-cork-float.md:54` relies on a 64 m/s² region clamp and fluid buoyancy; `docs/design/physics-core-and-soa.md:179` (§6) gives 12 and 16 m/s² limits, with liquid buoyancy as the `ENGINE-LIQUID` target.
  - 20 citations of the former `:396` and 4 of `:327` say tunnelling "is excluded" for box or hollow colliders. `docs/design/physics-core-and-soa.md:136`, `:199` (§5.2, §7) now state that bound only as a target and as not qualified beyond spheres.
  - E43 lists every citing line.

  owner: each element's own slice when it next edits its spec. Routed by the coordinator.

### Carry-forward, from the delete-declaration-colliders slice — 25 November 2026

- Element-document line citations moved by this slice (the deletion and its test changes). source: `spec-delete-declaration-colliders.md`, coordinator ruling 3 (run-log E5) and decision 38. summary: deleting `Colliders => [];` from the 45 declarations and the moving-body collider slots, and the slice's test edits and added tests, moved lines in every `elements/*/*ElementDeclaration.cs` (one line up after the deleted member; the Clutch, Conveyor, ImpactLever, Motor and Springboard declarations two after their moving body) and in `CuriousContraptions.Bundle/BundleValidator.cs`, `SignalBundleValidation.cs`, `tools/BundleElements/SceneGeometryExtractor.cs`, `BundleGenerator.cs`, `CuriousContraptions.Abstractions/IPuzzleElementDeclaration.cs` and the test files `PackageRuntimeParityTests.cs`, `VisibleSolidColliderTests.cs`, `ClutchTests.cs`, `MotorTests.cs`, `MechanicalCoordinateBindingsTests.cs`, `DirectionalCompositionTests.cs`, `DrivenSurfaceBindingTests.cs`, `WoundSpringContractTests.cs`, `BundleRoundTripTests.cs` and `PortLocatorTests.cs`. Line citations to them in 288 documents under `docs/planning/elements/` still name the baseline (`c3456907`) lines; their content claims were corrected in this slice where they became false. Current documents outside that folder were refreshed. evidence: the slice's run log (the entry recording the citation refresh). owner: each element slice, which re-reads every cited line at its dispatch baseline.
- Citations of `CuriousContraptions.tests/VisibleSolidColliderTests.cs` after line 128, moved two lines down by part B2's `tennis` row. source: `spec-elements-visible-solid-remainder-b2.md`, coordinator ruling 1 (run-log E4). summary: at the baseline, `git grep -o -E 'VisibleSolidColliderTests\.cs:[0-9]+' 466ff4ca -- docs/planning/elements | awk -F: '$NF>128'` gives 136 citations in 99 documents (`awk -F: '$NF>128 {print $2}' | sort -u | wc -l`), and the same command on `spec-elements-visible-solid-remainder-c.md` gives 1; part B2 does not refresh them (run-log E8). The count is of the `VisibleSolidColliderTests.cs:N` form only; continuation lines after a first citation (chains such as `…cs:860`, `:725`) and range ends (such as `:63–162`) past `:128` also move, so the owner re-reads those too. XB-04 (`completion-ledger.md:318`) was refreshed. Part C (`spec-elements-visible-solid-remainder-c.md`) moves the file again: every line from the class summary (`:18`) on, by more after its added constants, `Specs` rows, matcher members (`GasRadius`, `Ring`, `Annulus`, `RingError`, `Imported`), fact and helpers and `Feature` arms; it refreshes no element-document citation of the file, and none of its own four element documents cites it. Part C also moves `CuriousContraptions.tests/WindmillAdmissionTests.cs` 21 lines down from `:245` on (the new `TheCaptureExemptsEveryColliderOfItsOwnWindmill`; for example `:281–289` → `:302–310`, cited by lane 2's `spec-s5c-one-wire-schema-file.md`, which this slice does not edit) and `CuriousContraptions.tests/BalloonArtTests.cs` one line down from `:1` on (a `using`; for example `:10` → `:11`), its new theory appended after the last test; its own four element documents are refreshed. owner: each element slice, which re-reads every cited line at its dispatch baseline; for the S5c contract, lane 2 at its dispatch.

### Carry-forward, from visible-solid part C — 26 November 2026

- The Battery's marks stand proud with no collider. source: `spec-elements-visible-solid-remainder-c.md`, review pass 1, BH7 (run log E10, E16). summary: `Visual/Mark_0`–`3` (`BoxMesh` 0.02 m deep) and the plus bars (0.015 m) stand 15–20 mm proud of the Battery's face with no collider, so a ball resting against the face sinks into them; part C corrected only the `VisibleSolidColliderTests.cs` battery-row comment to say so. evidence: `elements/Battery/battery.tscn:30–40`, `:68–94`. owner: the Battery redraw planned at `docs/planning/elements/readiness/batch-b.md:77` (prints flush as `QuadMesh`).
- Decorative entries that rest on containment are not asserted. source: part C, review pass 1, IA6 (run log E10, E16). summary: the visible-solid table classifies the Balloon's carrier and the Windmill's blade tips decorative because they lie inside a solid (checked by the planning audits' geometry, audit 5), but no test asserts the containment. owner: `ENGINE-ART-SOLIDITY`, which makes decorative entries declared, cited and checked.
- Element specs' "until S3" lines, left by DOC-ENGINE-STATUS. source: lane 1 coordinator, at part C's publication merge with `origin/main` (27 November 2026; part C run log E20). summary: DOC-ENGINE-STATUS left 91 lines under `docs/planning/elements/` that say a behaviour or list holds "until S3"; S3 is published (`3a80c6a8`), so those lines are stale. evidence: `git grep -n "until S3" -- docs/planning/elements` (91 lines at `2c3a936d`). owner: each element slice, which refreshes its own spec's "until S3" lines at its dispatch baseline, as it re-reads its cited lines.

### Census literal for added `LEVEL-` headings, from the lettered level ids slice — 24 November 2026

- source: `spec-tool-lettered-level-ids.md`, decision D5.
- summary: the slice that authors each of the other 73 lettered levels adds its `LEVEL-` heading to `docs/planning/invest/campaign.md`; any slice that adds, removes or changes an authored placement or planned part (locked or movable) updates its `FIX-` row in `current-consumers.md`. The live check `CurrentCatalogueTests.ActualPartIdentityTableDeclaresEveryCatalogueResource` holds the `FIX-` rows to `content/puzzles.json`. No census constant, lettered-id list, fixture count or source count is pinned any more.
- evidence: `tools/Coverage/CurrentCatalogue.cs` (`ValidateFixtures`, run by `CurrentCatalogue.Read`).
- status, 9 December 2026: the pin and constant duties are **Resolved** by `delete-doc-reading-tests` (`spec-delete-doc-reading-tests.md`), which deleted `DeclaredHeadingCount` and the pinned tests; the heading-authoring work above remains.
- status, 2 January 2027: the heading census (`CountDeclaredHeadings`) is deleted by the slice [`ownership-tool`](spec-ownership-tool.md). Only `Ownership --oracles .` ran it on the repository's own documents, by hand.
- owner: the slice that authors each of the other 73 lettered levels and adds its heading. No slice queued.

### Coverage manifests still bind the removed fixtures, from the content housekeeping slice — 25 November 2026

- source: `spec-content-campaign-housekeeping.md`, coordinator decision 3 (25 November 2026; its run log, entry 5).
- summary: `docs/coverage/**` (`catalogue-elements.json`, `source-inventory.json`, the `engine-capabilities` fixture shards and the README's counts) still binds the 182 fixtures of the 29 levels removed under owner decision 24d, and `docs/planning/general-engine-element-map.md:17` still counts 302 fixture source IDs; the current fixture table has 122. Both stay stale until the manifests are regenerated. Their only readers are the manual `Coverage audit-*` commands (`docs/coverage/README.md:12–14`), which already fail on main (`docs/coverage/README.md:30`); no required run reads them.
- evidence: `docs/planning/invest/current-consumers.md` (122 `FIX-` rows); `docs/coverage/README.md:7`, `:30`; `docs/planning/general-engine-element-map.md:17`.
- owner: the engine programme's coverage reconciliation, the same owner as the README's existing drift. No slice queued.

### Deferred from DOC-ENGINE-STATUS — 25 November 2026

- source: `spec-doc-engine-status.md`, ruling R5 (its run log, entry E3).
- summary: three `tools/e2e` comments misdescribe the pose ring: `tools/e2e/workshop-driver.ts:1141` calls it zero-copy, `tools/e2e/workshop-driver.ts:2` says the driver reads the ring, and `tools/e2e/engine-core-2a1.test.ts:2` names a "Triple Pose Ring". DOC-ENGINE-STATUS leaves them unedited.
- evidence: those lines at `37a259c9`; the current wording is in `docs/design/physics-core-and-soa.md` (§1, §3.3) and `docs/design/worker-transport-and-lifecycle.md` (§6).
- owner: S5c if it touches those lines, otherwise the post-catalogue browser phase that re-enables the `tools/e2e` suites. No slice queued.

- source: DOC-ENGINE-STATUS review pass 1, VG-1 (`spec-doc-engine-status.md`, Review Triage Log; its run log, entry E15).
- summary: automated anchor check in `ArchitectureDocsConsistencyTests`, including `DESIGN.md`, `docs/browser-physics-performance.md`, `docs/shared-clock-cadence.md`, `docs/simulation-presentation-bridge.md` and `docs/planning/invest/current-consumers.md`, with a broken-anchor control. When this entry was raised, the test resolved relative links but not their `#fragment`, and DOC-ENGINE-STATUS ran a one-off check instead, because its contract then forbade test changes.
- evidence: `CuriousContraptions.tests/ArchitectureDocsConsistencyTests.cs`; the one-off check in run log E15.
- owner: DOC-ENGINE-STATUS, its VG-1 repair (run log E24 to E32).
- status: **Resolved** by the DOC-ENGINE-STATUS VG-1 repair on top of `d4b84b4e` (run log E24 to E32).
  - **The rule.** One link rule, `EveryRelativeLinkInTheCheckedDocsResolves`, covers every relative link in the six authority docs and the 26 Markdown files the slice edited in `37a259c9..d4b84b4e`. The VG-1 repair's own edits to `engine.md`, `decisions.md` and `prd.md` add no links and are outside that set; widening the set is left to the next slice that edits it. Each link needs a tracked (`git ls-files`), case-exact target that is present in the worktree. A link with a `#fragment` also needs that anchor in its Markdown target.
  - **Parsing.** The documents are parsed by Markdig `[1.6.0]`, a CommonMark/GFM parser with GitHub auto-identifiers, in the test project only (E30, E32, E33). The test's class summary states the supported Markdown subset, with its enabled extensions, and its named limits. None of the limits occurs in the 27 checked documents.
  - **Negatives:**
    - a missing anchor, cross-file and same-file;
    - a missing file;
    - an untracked local file;
    - a tracked file deleted from the worktree;
    - a partial path name;
    - a path above the root;
    - a fragment on a non-Markdown file;
    - a line or directory fragment, which is outside the supported subset;
    - an `<a name>` or `data-id` that defines nothing;
    - an unquoted HTML value, or `href` or `id` on an element other than `<a>`;
    - an autolink with a scheme other than `http`, `https` or `mailto`;
    - a wrong-case path;
    - an unclosed fence;
    - a scheme other than `http`, `https` or `mailto`, which is checked as a path.
  - **Boundaries:**
    - code spans, fences and HTML comments are ignored;
    - a fence closed by its list item or blockquote is not reported;
    - entity-decoded HTML attribute values resolve;
    - links in blockquotes and quoted text are judged;
    - front matter is skipped only when closed;
    - titled, angle-bracket, reference-definition and `<a href>` links are read;
    - GitHub slugs come through Markdig.

- source: DOC-ENGINE-STATUS review pass 3 (`spec-doc-engine-status.md`, Review Triage Log; its run log, entry E17).
- summary: element documents may still cite the "Phase 1–5" tick diagram that DOC-ENGINE-STATUS replaced. Scope: the 43 files `rg -l 'Phase [1-5]' docs/planning/elements --glob '!**/readiness/audits/**'` lists at the review-pass-4 candidate, each to be checked, since a match may use "Phase" in another sense. Known diagram citations: EL-046 to EL-052 ("Phase 2 acoustic pass"), CAT-009 and CAT-069 (line citations of `docs/gpu-f32-physics.md:165`), and EL-176 item 4 ("`docs/gpu-f32-physics.md` draws optics in Phase 2"). Separately, the 14 files `rg -l 'deferred-work\.md:(209|211|212|221)' docs/planning/elements --glob '!**/readiness/audits/**'` lists cite stale line numbers for the drive-supply entry, whose stable reference is `deferred-work.md#engine-supply-demand`. EL-068, EL-196, EL-199, EL-217, EL-220, EL-221, EL-222, EL-233, EL-234, EL-237, EL-241, `readiness/batch-c.md:79` and `readiness/new-identities.md` cite `deferred-work.md:209`, `:209-213` or `:211` for binary drive supply; those lines have not held that entry since before baseline `37a259c9`. Two cite it for its stray `ElectricalSupply.Allocate` symbol wording (now `ElectricalSupply.Reserve`, PD-43): `readiness/batch-c.md:106` cites `:212`, a blank line at the baseline, and `readiness/completion-ledger.md:288` (PD-43) cites `:221`, which at the baseline belongs to an unrelated entry (P0-034).
- evidence: the redrawn diagram and its citation paragraph in `docs/design/physics-core-and-soa.md` (§4, Solver Model); the target slots are in the combined tick order (`docs/planning/elements/EL-176-red-laser-emitter.md#combined-tick-order`).
- owner: the coordinator to assign, for example each element's own slice or one records sweep. No slice queued.

<a id="restitution-mixed-manifold-rule"></a>
- source: DOC-ENGINE-STATUS review pass 6 (`spec-doc-engine-status.md`, Review Triage Log; its run log, entry E20).
- summary: the restitution mixed-manifold rule (`CuriousContraptions.Simulation/WorkshopConstraintSolver.cs:777`: a manifold's supporting points join a restitution group only when that manifold has no bouncing point) needs a decided target and an acceptance case. `_bmad-output/implementation-artifacts/spec-engine-supported-impact-restitution.md:92` treated dropping those points as a defect.
- evidence: `WorkshopConstraintSolver.cs:767-778` (`hasBounce` set from the manifold's points, then supporting points admitted only when it is false).
- decided: [Physics Core §5.6](../../docs/design/physics-core-and-soa.md#restitution-pass) item 4: a touched manifold's bouncing rows take their bounce target and its support rows keep their Relax law in the same PostBounce pass; `ENGINE-ROW-KERNEL` delivers it with its restitution acceptance. No separate slice.

- source: DOC-ENGINE-STATUS review pass 6 (`spec-doc-engine-status.md`, Review Triage Log; its run log, entry E20).
- summary: `_bmad-output/planning-artifacts/architecture.md:230` names an element and gives a buoyancy formula, $\mathbf{a}_b = (\rho_{\text{ambient}}/\rho_{\text{gas}} - 1)\mathbf{g}$, that the code does not compute.
- evidence: the code applies a declared acceleration through ambient loads (`CuriousContraptions.Simulation/WorkshopPhysicsEngine.Gas.cs:95-114`).
- owner: the coordinator to assign. No slice queued.

- source: DOC-ENGINE-STATUS review pass 6 (`spec-doc-engine-status.md`, Review Triage Log; its run log, entry E20).
- summary: `_bmad-output/planning-artifacts/epics.md:5458` (`ENGINE-FIELD-FORCE`, *Present today*) cites `SIM/WorkshopPhysicsCompiler.Gas.cs`, a path that does not exist.
- evidence: the file is `engine/gpu/WorkshopPhysicsCompiler.Gas.cs`.
- owner: the coordinator to assign. No slice queued.

- source: DOC-ENGINE-STATUS review pass 5, EFE5-d1 (`spec-doc-engine-status.md`, Review Triage Log; recorded in its run log, entry E20).
- summary: `_bmad-output/planning-artifacts/epics.md:4974` (`ENGINE-LIQUID`, *Present today*) says "buoyancy exists only for a gas-filled body in air", but ambient loads apply to any dynamic body.
- evidence: `CuriousContraptions.Abstractions/GasCouplingValues.cs:19-20` (the fraction is optional), `engine/gpu/WorkshopPhysicsCompiler.Gas.cs:36-39`, `CuriousContraptions.Simulation/WorkshopPhysicsEngine.Gas.cs:95-114`.
- owner: the coordinator to assign. No slice queued.

- source: DOC-ENGINE-STATUS review pass 7 (`spec-doc-engine-status.md`, Review Triage Log; its run log, entry E21).
- summary: `_bmad-output/planning-artifacts/epics.md:4931` (`ENGINE-GAS-NETWORK`, *Present today*) says "one finite gas store per body", but the code admits several gas stores on one body.
- evidence: `engine/gpu/GasSceneValidation.cs:39-41` (every store on the body is gathered and their reference masses summed).
- owner: the coordinator to assign. No slice queued.

- source: DOC-ENGINE-STATUS review pass 7 (`spec-doc-engine-status.md`, Review Triage Log; its run log, entry E21).
- summary: `ENGINE-ISLANDS-SLEEP`'s acceptance (`_bmad-output/planning-artifacts/epics.md`, the story's *Acceptance* list) has no case that would fail if the one-sided upward-normal support filters of restitution survived, although its *Deletes* line removes them.
- evidence: the filters at `CuriousContraptions.Simulation/WorkshopConstraintSolver.cs:739` (`ExpandRestitutionSupports`) and `:769` (`GatherRestitutionIsland`); the story's acceptance cases cover sleep, wake, drive confinement, resting stacks and the 8-point cap only.
- owner: `ENGINE-ROW-KERNEL`, which deletes both filters (its *Deletes*) and whose wall-and-floor restitution case fails if a wall support is left out of the restitution group; `ENGINE-ISLANDS-SLEEP` deletes nothing beyond the kernel.
- status: **resolved** by `ENGINE-ROW-KERNEL` (12 December 2026): `ExpandRestitutionSupports` and `GatherRestitutionIsland` are deleted with the replaced restitution pass; the kernel's restitution groups are `Rows/RestitutionGroups.cs`.

<a id="per-pair-split-reading"></a>
- source: ENGINE-ROW-KERNEL planning input (10) ([epics.md](../planning-artifacts/epics.md#row-kernel-planning-inputs)); coordinator ruling C-3, 10 December 2026 (`run-logs/spec-engine-row-kernel.md`, entry E6).
- summary: on a statically indeterminate contact set the kernel's split of the load over the contact pairs follows the canonical row order, whose handles follow declaration order ([Solver Annex, Rank](../../docs/design/physics-core-and-soa.md#solver-annex)), so a per-pair consumer reading the kernel's split would break order invariance. Ruled: a per-pair consumer (a contact-load sensor, a contact fracture window) on such a set reads its pair's share of the unique minimum-norm non-negative split of each body's summed reaction over the set, computed at L8.
- owner: `ENGINE-FRACTURE`, whose contact fracture window is the first per-pair consumer on an indeterminate set; it builds the reading and its acceptance with the window sum. `ENGINE-CONTACT-OBSERVATIONS` (D9, 20 December 2026, [contract](spec-engine-contact-observations.md)) reads no per-pair split: its integrity measure sums every point between the owner's colliders and one other body, so it is order-invariant by construction, and its contact-load row counts whole bodies. No ENGINE-ROW-KERNEL case reads a per-pair split.
- status: open (owner `ENGINE-FRACTURE`).

<a id="workshop-command-age-stall-qualification"></a>
- source: S6 ACK/schedule ownership, pass three I6 (`run-logs/spec-s6-ack-schedule-ownership.md`).
- summary: Browser tracks aged sent commands and charged terminal ACKs for Backpressure and TimedOut. Simulation uses its separate reliable physical-read receipt ledger. Qualify the command-age and worker stale-condition relationship described by the engine contract.
- evidence: `CuriousContraptions.web/wwwroot/workshop-client.ts` command age and service state, `CuriousContraptions.Simulation/Program.cs` run-loop debt admission, and the existing emitted runtime control that the current worker has no browser-originated reliable-stall setter.
- owner: P0-032 transport stall and worker-fault qualification at its existing gate. Ordinary exact lease and backpressure behavior has its own current native and emitted proof.

<a id="clock-composed-signal-documentation"></a>

- source: S6 oscillator visual occurrence ownership, affected review pass three (`run-logs/spec-s6-oscillator-occurrence.md`).
- summary: The CAT-017 declaration notes describe the older refusal of a second node-selecting signal capability. The shipped Clock authors one node, and the shared validator admits several typed nodes in a valid composition.
- evidence: [CAT-017 declaration](../../docs/planning/elements/CAT-017-clock.md#2-declaration); `ComposableSignalNodesTests.Entry` and `SameKindEventCuesSelectTheirExactSiblingAndReset` exercise multiple same-owner nodes and exact typed cue routing.
- owner: the coordinator to assign with CAT-017 documentation upkeep. Gameplay and required-now admission are covered. No new slice is queued.

<a id="signal-node-converter-non-string-test"></a>

- source: S6d signal node routes, review 35 Blind Hunter, deferred under Re-review scope (run log E212, `run-logs/spec-s6d-signal-node-route-tables.md`).
- summary: `SignalNodeIdConverter.Read` refuses a non-string `Id` token (`null`, a number) with the typed `JsonException` "A signal node requires an identity.", but no test reaches that branch; `SignalRouteTests.BundleReaderAdmitsSignalNodeTextByTheSameRule` covers only blank string text. Dropping the token check would turn a malformed bundle's typed refusal into an untyped `InvalidOperationException`.
- evidence: `CuriousContraptions.Bundle/BundleSchema.cs:172`; `rg "A signal node requires an identity"` finds only the converter and that test.
- owner: the next slice that changes the bundle identity converters. No slice queued.

<a id="test-quality-cleanup"></a>
### Queued code slice `test-quality-cleanup` (owner decision 24ag, 11 December 2026)

- source: a read-only test-quality audit of ENGINE-ROW-KERNEL's tests on branch `engine-row-kernel`, adopted in full by [owner decision 24ag](../../docs/planning/elements/readiness/owner-decisions-2026-11-22.md); the rules are the [test-quality rules](../../docs/testing-guidance.md#test-quality-rules) (P1–P6).
- place: the code slice right after `initial-overlap-refusal`, which follows `engine-row-kernel`, in the [current programme](../../docs/planning/invest/vertical-delivery.md#current-programme--repairs-the-engine-programme-every-element-then-browsers) (sprint key `test-quality-cleanup`), started from the published main that contains `initial-overlap-refusal`. Owner order, 19 December 2026 (the owner's AskUserQuestion answer "E after elements (Recommended)": the harness fix, the seam fix and B–D now, then elements; sub-slice E after the catalogue), with the coordinator's decisions of the same day under the owner's delegation: after sub-slice A, `law-harness-supply-per-tick`, then `engine-drive-source-settlement` (first planned as two slices, `engine-source-empty-threshold` and `engine-drive-unmet-share-resplit`, merged by the coordinator in `law-harness-supply-per-tick`'s review round 1), then `basketball-seam-flush`, then sub-slices B–D, then `docs-planning-graph-consistency` (before EL-223, coordinator decision O2), then element work (EL-223, S6e–S6g); sub-slice E after the catalogue is complete. Placing the engine work ahead of `basketball-seam-flush` is the coordinator's decision of 19 December 2026 under the owner's delegation, not the owner's order; the owner was told in the coordinator's chat update of 19 December 2026. Rationale: both of its rules fix gameplay defects this slice's probes found (a battery that never empties; a near-empty high-rated source stalling a drive beside a full one), and both test through the harness `law-harness-supply-per-tick` corrects. Sub-slice E before the LEGACY-0 gate is the coordinator's placement (19 December 2026, under the owner's delegation) inside the owner's "E after elements" order; it supersedes the coordinator's ruling W1(c) of 8 December 2026 (LEGACY-0 immediately after `catalogue-native-closure`, `spec-docs-autonomy-closure.md:41`, `:194`).
- scope:
  - first restate ENGINE-ROW-KERNEL's story acceptance cases ([epics, Story ENGINE-ROW-KERNEL](../planning-artifacts/epics.md#story-engine-row-kernel-one-row-table-one-island-kernel-no-trials)) to the [acceptance cases](../../docs/testing-guidance.md#acceptance-cases) convention, naming its structural checks, such as the L6 invocations per substep, as architecture guards, before removing any structural assertion;
  - apply P1–P6 to ENGINE-ROW-KERNEL's tests (about 220 new test methods, mostly on built solver views) and to the other offenders a sweep finds: a sweep of `CuriousContraptions.tests/` and `tools/*Tests*/` for assertions on row tables, reserved shares, pass masks or call counts, production constants in expectations, and helpers that reproduce production steps, every finding included whether or not it is in an ENGINE-ROW-KERNEL class;
  - rewrite each built-view test to its Run scenario unless a stated no-Run reason applies ([test-only interfaces](../../docs/testing-guidance.md#test-only-interfaces));
  - merge duplicates, for example the per-class rollback tests into one discard-and-retry scenario;
  - remove assertions on internal structure, keeping only checks the spec names as architecture guards;
  - net test count down, each deleted test recording which test covers its behaviour (AGENTS.md's test-deletion rule);
  - ENGINE-ROW-KERNEL's deferrable review finding: `GyroscopicTermTests.TheCarryHoldsACarriedSpinAboveTheClampToTheClampAlongItsDirection` asserts its precondition as `carried.Length() > WorkshopConstraintSolver.SpinClamp` (`GyroscopicTermTests.cs:279` at `ec266acc`), a production constant, and bounds the committed length above by `AngularVelocity.MaximumSpeed` (`:281`); sub-slice A writes the precondition as the literal `> 128 rad/s` ([Physics Core §7](../../docs/design/physics-core-and-soa.md#game-grade-envelope), Max Speeds) and the committed length's range as `[126.72, 128]` rad/s, so the test no longer takes its oracle from the code it checks. Pass-2 repair T7 then replaced that built case with the Run `GyroscopicTermTests.AFreeTumbleTheCarryDrivesPastTheSpinClampIsHeldToIt`: a free 1 : 2 : 3 body at 120 rad/s off its principal axes, whose highest committed spin must reach the clamp and stay at or under §7's 128 rad/s;
  - delete every ENGINE-ROW-KERNEL exemption clause owner decision 24ag added (the testing guidance's test-quality rules paragraph and reviewer checklist lead-in, the role cards' Implementation owner and Blind reviewers lines, and the build-auto, build, code-review and review customizations), in sub-slice D below;
  - `ThinWallHollowContactTests`' test-design items from initial-overlap-refusal's pass-15 Verification Gap re-check, moved here by the owner's decision of 15 December 2026 (that slice's final narrow repair; [contract](spec-initial-overlap-refusal.md), Review Triage Log, pass 15), on the tree published at `fcb52bda`:
    1. the §7 Launch paraphrase at lines 171–172 says "every body's unpaid speed at any time", but §7 bounds a passive body's unpaid upward speed on leaving its supports;
    2. `TransientDisplacement` cites Island Energy's windowed 1/128 m as a run-wide drift bound; cite the defect gap or §7 Creep instead;
    3. the support range is stated two ways ("44 to 62 mm" and "about 44 mm"), and the drift note gives no single predicted value;
    4. in the 3 mm row, a comment now sits above `AssertNoDrift` instead of `AssertAtRestOnTheEnd`;
    5. `Seat.Max` carries `Lateral`, but `rest.Lateral` is never asserted;
    6. the class summary omits sideways drift;
    7. the `LaunchSpeed` helper restates the §7 formula, for the rule-3 (production constants) sweep.
  - the owner's instruction of 16 December 2026, binding on every sub-slice: "make sure that the tests are actually testing the behaviour of the physics engine and arent trying to replicate values exactly". Assertions state behaviour (a direction, an ordering, a relation between observed quantities, a no-gain bound, equivalence with a fresh Run or a control, a gameplay threshold); an exact number only where it is the contract. Sub-slice A audited every test it added or changed (run log E11 of its contract); B-E apply the same audit to their classes.
  - production constants left in assertions A did not add or change, found by A's pass-2 audit, for the rule-3 sweep (the sub-slice that owns each class). Fixed in A's pass 3 (F7, cited literal 1e-4): `ContactWorkKickTests.cs:350` (in C the literal and its cap-share oracle were replaced by observed relations, `:680-682`), `ContactWorkReleaseReaderTests.cs:138` (its test deleted in pass 4, O2), `RotaryCaptureRowTests.cs:62` (row deleted) and `:112` (its test deleted in A's pass-4 follow-up, E15, covered by the Run `ARecedingCartsRecoilIsBoundByTheRowsUnspentShare`). Fixed in sub-slice C: `ShaftPaidJetAllowanceTests.cs:53` (`AirflowStep.GrantedLimit` as an oracle; deleted with its built test, covered by Runs), and the `DriveLedger.DriveResidual` use in `FiniteWorkActuatorRowTests` (now half the target speed, the gap to a launched box). `RowAssemblyTests.cs:466` (`DriveLedger.DriveResidual`) was fixed in sub-slice B. Fixed in sub-slice D ([contract](spec-test-quality-cleanup-d.md)): `ContactWorkInstanceTests.cs:22` (the cited 2⁻⁶ m/s floor), `ContactKick` (deleted; its uses in `ContactWorkInstanceTests`, `WorkshopPhysicsEngineTests`, `EnergyStoreContractTests` and `EventRingConsumerTests` replaced by relations on the observed leave speed, debit and balance), every `DriveLedger.DriveResidual` use in test expectations (`LinearPusherTests`, `DeclaredPrismaticDriveTests`, `CannonIntegrationTests`, `FiniteWorkGeometryIntegrationTests`, `FiniteWorkResponseTests`, `MotorTests`), the `ContactSlop`, `SpeedClamp`, `SubstepSeconds`, `DriveImpulseLimit`, `PushSpeed` and `LossBound` reads in D's expectations, the `MinimumHalfExtent` reads in its deleted cylinder tests (`FiniteWorkGeometryIntegrationTests.cs:52` and `:97` keep it as a scene input, the thinnest admitted barrier, not an expectation), and, on review I-M1 of `9ea6484d`, the `PhysicalTolerance.ActuatorStopSlopMetres` and `ActuatorObservations.RestSpeed` bounds of `PrismaticRetentionTests` (six) and `LatchSupplyFixtureTests` (three), now the cited literals 0.5 mm (Physics Core §7 Joint Rest Error) and 0.01 m/s (§5.3 sleep threshold). Production constants in classes ENGINE-ROW-KERNEL did not change belong to sub-slice E's sweep, and so do, by the coordinator's ruling on that review, the same two constants in `LinearPusherTests.cs:55`, `:91`, `:93`, `:97`, `:98`, `:448` and `DeclaredPrismaticDriveTests.cs:406`, `:413`, `:450`–`:453` (lines at the review-fix candidate).
- acceptance: every ENGINE-ROW-KERNEL test and every changed test passes the [reviewer checklist](../../docs/testing-guidance.md#reviewer-checklist); the test count is lower than at ENGINE-ROW-KERNEL's publication; one full local round with 0 failed and `Skipped: 0`.
- split (decision D1 of [sub-slice A's contract](spec-test-quality-cleanup-a.md), 15 December 2026): ordered sub-slices, each one candidate with one approval and each lowering the test count from its start:
  - **A**, done, published `a9a48b09` ([contract](spec-test-quality-cleanup-a.md)): ENGINE-ROW-KERNEL's acceptance restated with architecture guards G1–G5; the ledger, rollback, diagnostics and architecture classes; `GyroscopicTermTests` (the item above); the seven `ThinWallHollowContactTests` items; and nine covered cases from B's classes;
  - **B**: the ten built-view kernel classes (`RowAssemblyTests`, `SubstepPassesTests`, `StoppedSolveTests`, `KernelPostconditionTests`, `RedundantRowFitTests`, `StackedContactSolveTests`, `RowKernelRestTests`, `RowSourceIntakeTests`, `TransmissionWindowTests`, `ContactObservationsTests`), with new Runs for the redundant ring, the redundant joints, the tilted cylinder and the stop rule, the captured views and `RowViewFixtureFile` deleted, and guard G4's row-count precondition removed. Done, published `b35501d5` ([contract](spec-test-quality-cleanup-b.md)): 78 → 45 cases; 16 built cases stay as owner-delegated exceptions (coordinator decisions D6–D8 and the rulings on review round 1), among them the energy-certificate case, whose view and `RowViewFixtureFile` therefore stay ([its entry](#energy-certificate-stop-reachability); six more have reachability entries, [#redundant-fit-whole-scale-reachability](#redundant-fit-whole-scale-reachability) and [#kernel-branch-reachability](#kernel-branch-reachability)); `RowAssemblyTests.cs:466` (`DriveLedger.DriveResidual`, above) went with its deleted test;
  - **C**, done, published `aac45b0c` (19 December 2026; receipt in its [contract](spec-test-quality-cleanup-c.md)): the other 23 classes ENGINE-ROW-KERNEL added, deciding their declaration-order rows on their merits; when it rewrites `TransmissionRowTests.cs:251` (a raw ABI impulse read, cited by A as covering the deleted box-row bound case), it keeps an observable of the box-row bound (A pass-1 R2); it also owns `#carried-state-reachability`;
  - **D**: the test methods ENGINE-ROW-KERNEL changed in its 78 modified files, and the 24ag exemption clauses (the item above: `testing-guidance.md:5`, `:177`, `:197`; `role-cards.md:19`, `:65`; `bmad-build-auto.toml:22`, `:63`; `bmad-build.toml:100`; `bmad-code-review.toml:84`; `bmad-review.toml:22`), re-running `--bmad-check`. Done, published `5d8871c6` (20 December 2026, SnapshotApproval Pass; [contract](spec-test-quality-cleanup-d.md), receipt there): the clauses deleted, 247 methods audited and 122 findings disposed at `9ea6484d` (run log E5: 110 fixed, 10 fixed with a cited gameplay bound whose defect value is not predicted, 1 rejected with reason, and 1 STOP to the coordinator, `WorkshopPhysicsLawTests.AReorientingAnisotropicBoxReceivesNoMoreKineticEnergyThanItsContactWorkDebit`'s allowance, which no design row gives); both independent reviews of `9ea6484d` failed on lost checks and leftover oracles the audit missed (among them nine production-constant bounds, above, and the ten failure notes without a predicted defect value), all fixed in the review-fix batch (contract, Review Triage Log; run log E8), the STOP resolved by §7 Island Energy read past the event window (the fallback of coordinator ruling I-M2; its primary reading, a free-tumbling control, could not isolate the contact) and a Store & Drive Ledgers row for the paid case; the `:4617` Linear pusher case added;
  - **E**: the repository sweep of the scope above, after the catalogue is complete (owner order, 19 December 2026) and before the LEGACY-0 gate (coordinator placement, 19 December 2026, under the owner's delegation; supersedes ruling W1(c) of 8 December 2026).
  A later sub-slice that deletes or renames a test a restated ENGINE-ROW-KERNEL case names updates that case in `epics.md` in the same candidate; one that changes or deletes an assertion recorded as covering a deleted test re-establishes that coverage in the same candidate.
- owner: this slice. Status: in progress; sub-slice A published, B–D are the remaining scope before element work and E follows the catalogue. The acceptance's "every ENGINE-ROW-KERNEL test passes the reviewer checklist" is met at D's close.

<a id="store-paid-drive-branch"></a>
### Store branch of `BudgetResolver.Resolve`, run by no Run (test-quality-cleanup A, decision D4)

- source: decision D4 (coordinator, 15 December 2026) of [sub-slice A's contract](spec-test-quality-cleanup-a.md); its run log, `run-logs/spec-test-quality-cleanup-a.md`, entries E5 and E7.
- summary: no delivered declaration pays a drive from a store, so the store branch of the drive ledger's resolution runs in no Run: drive rows never get a store payer, since only the two release families set one and `Resolve` skips both before the branch. The branch is the [drive ledger](../../docs/design/multi-domain-simulation.md#drive-ledger)'s law for store-paid drives; sub-slice A changes no production code. Its eleven built cases stay, each with the no-Run reason "no delivered declaration pays a drive from a store" in the test, because a test of live code with no Run coverage is not deleted.
- evidence (lines at `ec266acc`): `CuriousContraptions.Simulation/Rows/BudgetResolver.cs:59-60` (`Resolve` skips the `FiniteWorkActuatorRelease` and `ContactWorkRelease` rows), `:63-74` and `:84-89` (a drive row's store share), the store part of `Delivers` (`:200-201`) and of `Reserve` (`:210`); `StorePayer` is set only at `ContactRowAssembly.cs:200` and `FiniteWorkAdmission.cs:114`; the drive `Demand` column the branch splits a store's balance by is written at `JointRowAssembly.cs:192`.
- cases ENGINE-SUPPLY-DEMAND must prove by Run (eleven, by method and theory row, on built tables today):
  - `DriveLedgerResolutionTests.DrivesOnOneStoreSplitItsBalanceByDemand`, rows `(.006f, false)` (scarce) and `(10f, true)` (ample);
  - `DriveLedgerResolutionTests.AFiniteWorkReleaseReservesItsFullShotBeforeTheStoresDrives`, rows `(true)` and `(false)` (its release half is also asserted on a Run, `AirflowSupplyIntegrationTests.DiscreteReleasePrecedesSharedContinuousJouleAllocation`; the store's drives are the store branch);
  - `RowDebitTests.AStorePaidDrivesDebitIsItsStoresAndEqualsItsCharge` (formerly `EachChargedRowRecordsItsOwnDebitAndOtherRowsNone`, renamed by C when its spent-lane row went; its drive paid from a 20 J store);
  - `RowDebitTests.ARowsPayersAreOneSetOfGrantsAndStoresResolvedTogether` (`…SettledTogether` until E15), all six rows, `(true, true, 20f, false)`, `(true, true, .3f, false)`, `(true, true, .3f, true)`, `(true, false, 20f, false)`, `(false, true, 20f, false)` and `(true, true, 0f, false)`, each declaring the store-paid drive.
- pass-4 follow-up (run log E15, 17 December 2026): the parts of these cases outside the store branch left them. The release half of `AFiniteWorkReleaseReservesItsFullShotBeforeTheStoresDrives` (its shot's cap, read by a row-family lookup) is deleted, covered by `AirflowSupplyIntegrationTests.DiscreteReleasePrecedesSharedContinuousJouleAllocation`; the L8 half of `ARowsPayersAreOneSetOfGrantsAndStoresSettledTogether` (the one debit split over lane and store by their offers, and its inline Push, Finish and Charge) moved to the L8 charge test interface, `DriveLedgerChargeTests.AMixedRowsOneChargeIsSplitOverItsPayersByTheirOffers` (deleted in E17 as a duplicate of the Run `DriveRequestSplitTests.AnEitherGateFedByTwoBatteriesIsPaidByBothByTheirRatings`), and the test, now asserting L4's resolution only, is renamed `ARowsPayersAreOneSetOfGrantsAndStoresResolvedTogether`. What remains of each is the store branch's L4 resolution, reported to the coordinator as a STOP: no Run reaches it (above), L4 resolution is not a declared test interface (`docs/testing-guidance.md`, interface table), and no owner exception covers it.
- unreachability evidence (lines at the E16 candidate): `StorePayer` is written only at `FiniteWorkAdmission.cs:114` and `ContactRowAssembly.cs:200`, for the `FiniteWorkActuatorRelease` and `ContactWorkRelease` rows, and `BudgetResolver.Resolve` skips both families before the store branch (`BudgetResolver.cs:60-61`); a capture reaches a store only as a consumer-set member, which takes the consumer path. So no drive row resolved by `Resolve` has a store payer, and no Run reaches the branch.
- owner ruling (18 December 2026, AskUserQuestion relayed by the coordinator, "Keep tests; C decides code"): `DriveLedgerResolutionTests.DrivesOnOneStoreSplitItsBalanceByDemand`, the drive half of `DriveLedgerResolutionTests.AFiniteWorkReleaseReservesItsFullShotBeforeTheStoresDrives` and `RowDebitTests.ARowsPayersAreOneSetOfGrantsAndStoresResolvedTogether` stay on built tables as owner-approved exceptions, each labelled so in its test with this evidence (run log E16).
- owner: sub-slice C (engine tier) decides whether the store-paid drive branch of `BudgetResolver.Resolve` (its store share, the store part of `Delivers` and `Reserve`, the `_want` and `_demandSum` demand split and the drive `Demand` column) is deleted. If it is, the excepted tests go with it, and so does the store-paid row of `RowDebitTests.EachChargedRowRecordsItsOwnDebitAndOtherRowsNone`, to which the coordinator applied the same ruling in E17 (N7; the owner was told and did not object). Its label says so (reworded in E18, M3), and its other rows left it in E18 except the spent-lane row, which `#law-harness-supply-per-tick` decides. If C keeps the branch, `ENGINE-SUPPLY-DEMAND` (sprint key `engine-supply-drive-demand`), which owns the store-paid drive forms ([Story ENGINE-ROW-KERNEL](../planning-artifacts/epics.md#story-engine-row-kernel-one-row-table-one-island-kernel-no-trials), the source-balance case at `:4653`), proves each case above on a Run of a store-paid drive, then rewrites the built case to that Run or deletes it under the test-deletion rule. Status: decided by C (kept); open, with `ENGINE-SUPPLY-DEMAND`.
- decision (sub-slice C, decided 19 December 2026 by implementer under owner delegation; [C's contract](spec-test-quality-cleanup-c.md)): the branch is kept, with its eleven built cases and their labels unchanged. The [drive ledger](../../docs/design/multi-domain-simulation.md#drive-ledger) specifies the store's other L4 budgeted rows reserving their shares split by demand, a drive's demand its rated power × h, and the planned [`ENGINE-SUPPLY-DEMAND`](../planning-artifacts/epics.md) acceptance (`epics.md:4721-4735`) needs a store-paid drive through that split (the drive-and-kick store split, the 1 J holding drive), so deleting it would cut a planned story's acceptance. `ENGINE-SUPPLY-DEMAND` owns proving it, as the owner line says.
- resolved (ENGINE-SUPPLY-DEMAND G2, 21 December 2026; [contract](spec-engine-supply-drive-demand.md) D1, D10, run log E12): a drive whose closed route reaches a powered store node names that store as its row's store payer (`LedgerProvision.Store` and `Assign`, from `PhysicsTickInputs.DriveStores`), so Runs reach the branch, and the owner exception's reason (no Run reaches it) is gone. The eleven built cases are deleted with `DriveLedgerResolutionTests.cs` and `RowDebitTests.cs`, each row covered by a Run in `SupplyDemandTests`: `DrivesOnOneStoreSplitItsBalanceByDemand` scarce → `TwoStoreDrivesSplitAScarceStoreByDemand` (SD13), ample → `ADriveOnALaneAndAStoreSpendsThemAsOnePayerSet`'s store-alone row (SD11); `AFiniteWorkReleaseReservesItsFullShotBeforeTheStoresDrives` `(true)` → `ALaunchersFullShotPrecedesAMovingStoreDrive` (SD14), `(false)` → its control; `AStorePaidDrivesDebitIsItsStoresAndEqualsItsCharge` → `AMovingStoreDrivesStoreFallsByItsCommittedWork` (SD15); `ARowsPayersAreOneSetOfGrantsAndStoresResolvedTogether` `(true, true, 20f, false)` → SD11's shared row (the lane counted in the want), `(true, true, .3f, false)` and `(true, true, .3f, true)` → SD13's demand split with SD11's both declaration orders, `(true, false, 20f, false)` and `(true, true, 0f, false)` → SD11's lane-alone row (empty store), `(false, true, 20f, false)` → SD11's store-alone row. Status: resolved.

<a id="substep-grant-remainder"></a>
### Reachability of the remaining-grant clause of `LedgerPayers.SubstepGrant` (test-quality-cleanup A, decision D5)

- source: decision D5 (coordinator, 15 December 2026) of [sub-slice A's contract](spec-test-quality-cleanup-a.md); its run log, `run-logs/spec-test-quality-cleanup-a.md`, entries E5 and E7.
- summary: a consumer's substep share of its tick grant is G_sub = min(grant ÷ N, G_rem), G_rem the grant less the work already debited from it this tick, the specified law ([Multi-Domain §1, drive ledger](../../docs/design/multi-domain-simulation.md#drive-ledger)). The G_rem term binds only after a lane has been debited more than its substep share within the tick, and no Run is known to do that: an L8 lane debit is at most its substep amount, and airflow lanes are not proven. The clause's one built test is kept, with its reason in the test: "a lane debited more than its substep share in one substep (0.9 J against 0.25 J), which no Run produces".
- evidence (lines at `ec266acc`): `CuriousContraptions.Simulation/Rows/LedgerPayers.cs:45-46` (`SubstepGrant`'s `grant − debitedThisTick` clause); the kept test `LedgerProvisionTests.TheNextSubstepsShareIsTheGrantLeftWhenItIsBelowGrantOverN`.
- owner: `ENGINE-SUPPLY-DEMAND` (sprint key `engine-supply-drive-demand`), which settles whether any Run reaches the clause; if one does, the built test is rewritten to that Run. Status: open.
- pass-4 follow-up (run log E15, 17 December 2026): reported to the coordinator as a STOP. By reading, no Run reaches the clause: L8 debits a payer within its reserved share plus its unreserved amount (`DriveLedger.Charge`, `Pay`), and the airflow receiver work joins a payer's debits only as energy its step reserved on it (`WorkshopPhysicsEngine.RowLedger.cs`, `DebitAirflowReceivers`), so a lane is debited at most its substep amount, grant ÷ N; after k < N substeps the grant less the debits is at least grant ÷ N, and the minimum is always grant ÷ N. `LedgerProvision` is not a declared test interface, and no owner exception covers the case.
- owner ruling (18 December 2026, AskUserQuestion relayed by the coordinator, "Keep tests; C decides code"): `LedgerProvisionTests.TheNextSubstepsShareIsTheGrantLeftWhenItIsBelowGrantOverN` stays as an owner-approved exception, labelled so in the test with the evidence above (run log E16). Sub-slice C (engine tier) decides whether the G_rem clause of `LedgerPayers.SubstepGrant` is deleted, so that G_sub = grant ÷ N. If it is, the test goes with it; if C keeps the clause, the `ENGINE-SUPPLY-DEMAND` owner line above stands. Status: open, with C.
- decision (sub-slice C, decided 19 December 2026 by implementer under owner delegation; [C's contract](spec-test-quality-cleanup-c.md)): the clause is deleted, so G_sub = grant ÷ N, with what only it used (`LedgerProvision.Settle`, the per-lane debited state and its call after `DebitAirflowReceivers`) and the excepted test; Multi-Domain §1's drive-ledger text now states G_sub = grant/N. Reason: L8 debits a lane at most its substep amount, so the clause could bind only by f32 rounding; one rule is kept. The `ENGINE-SUPPLY-DEMAND` owner line above no longer applies. Status: resolved.

<a id="row-kernel-uncovered-cases"></a>
### ENGINE-ROW-KERNEL acceptance parts with no test yet (test-quality-cleanup A)

- source: sub-slice A's restatement of [Story ENGINE-ROW-KERNEL](../planning-artifacts/epics.md#story-engine-row-kernel-one-row-table-one-island-kernel-no-trials)'s acceptance (coordinator ruling, 15 December 2026: the restatement claims no coverage it does not have). Each part below was checked against the tests in the tree; none asserts its observable in a way its defect would fail.
- summary and owner, one line per part (each owner adds a test that observes the part on a Run, or on a built input with its no-Run reason stated, under [testing-guidance](../../docs/testing-guidance.md#acceptance-cases)):
  - `:4610`, a jointed load above R_adm running with no refusal and meeting every row §7 guarantees above it (the cube drop above R_adm is tested; the jointed load is not): sub-slice C, in `RowKernelLoadRatioTests`. Closed by C: the R = 2047 rows of `AKnobOnItsStopHoldsARopeHungLoadAtTheAccurateRatioWithinJointRestError`.
  - `:4617`, the Linear pusher's grant term: unchanged at the defaults (60 W granted whole), and above 120 W its cruising force falling to 120 W ÷ (`speed` + ε_v), 80 N at 1.5 m/s and 30 N at 4 m/s with `force` 100 N (`LinearPusherTests` bounds tick work and checks motion, not the cruising force): sub-slice D, in `LinearPusherTests`. Closed by D: the three rows of `ObstructionStopsTheHeadAndReportsBlockedWhileAnAdjacentWallDoesNot` (40 N whole at the defaults; 80 N and 30 N with `force` 100 N), the held push read as the committed drive impulse × 480.
  - `:4628`, on the actuator's rig: a second region declaring a 0.3–0.4 m window firing the 0.35 m cube and refusing the 0.25 m cube `Unseated`; the 0.25 m cube turned 45° about the region's axis refused by the first region and fired by the second; a static box overlapping the region, named as its target, read `Empty`; a refused request living only for its substep, the store filling to 20 J afterwards firing nothing without a new request: sub-slice C, in `FiniteWorkActuatorRowTests`. Closed by C: the second window, the 45° turn and the static named target (`Extra.StaticNamed`) are rows of `ARequestReadsTheFirstResultThatApplies`, now a Run, and the refused request is `ARefusedRequestLivesOnlyForItsSubstep`. The static named target was refused at admission until C (coordinator decision, 19 December 2026): C admits it, its occupants being dynamic target bodies only, per Physics Core §5.5.
  - `:4629`, a release that does not close in its substep claiming nothing: the 2 kg sphere leaving at 3.23 m/s with 9.22 J left, then the 1 kg sphere kicked from that remainder to 3.10 m/s (the Run `ContactWorkKickTests.AReleaseFiresWhenTheOwnersSecondColliderCarriesTheLanding` covers the unclosed release's no-kick, not the next substep's share; the built `AReleaseOnAContactThatDidNotCloseExpires` was deleted in A's pass 1): sub-slice C, in `ContactWorkKickTests`. Closed by C: the delayed row of `TwoReleasesOnOneStoreSplitItsBalanceAmongTheReleasesThatClose` (the 1 kg sphere dropped 0.5037 m at the same moment, since the written one-substep-later drop of 0.5 m leaves its gap outside the speculative margin; the restated case says so).
  - `:4652`, the bounce that keeps energy a non-bouncing contact transferred in the substep without exceeding it, the behaviour of the deleted `WorkshopPhysicsLawRestitutionTests.ABounceRetainsEnergyTransferredByANonBouncingContactWithoutExceedingIt` (`RestitutionPassTests.TheEnergyCapScaleIsTheLargestFeasibleFactor` tests the cap's closed form for a given cap, not that the cap holds the transferred energy; `WorkshopPhysicsLawRestitutionTests.IncomingContactFundsSupportedReceiverLiftWithoutCreatingEnergy` lifts its receiver by the bouncing contact itself): sub-slice C, in `RestitutionPassTests`. Closed by C: `ABounceSharedThroughANonBouncingContactKeepsItsGroupsStartingEnergyAndNoMore` (energy flowing out of the bouncing body into a resting neighbour; the inward case has no Run, reported to the coordinator).
- not listed here: R1's 4× and 16× ratios and the fair-scene cost gate, recorded at the named performance gate (P0-034) with no test; the braking record's −2.0 J charge, the store branch [ENGINE-SUPPLY-DEMAND owns](#store-paid-drive-branch).
- status: open; each line closes when its owner's test lands and the story's case cites it. C's four lines are closed.

<a id="carried-state-reachability"></a>
### Carried-state roll-back paths no Run reaches (test-quality-cleanup A)

- source: sub-slice A's rollback merge (T4): no absorbed engine-level roll-back test passed T0 against the merged `DeviceDiscardRetryTests.ADiscardedTickLeavesNoCarriedStateInItsRetry`, so all are kept with their reasons (coordinator ruling, 15 December 2026).
- summary:
  - `Clear()` on the carried-state stores (warm store, capture reactions, chamber departures, shaft allowances) runs in production only at transport Initialize: Reset swaps in a new engine (`CuriousContraptions.Simulation/BrowserGpuTransport.cs:52`, `:112`), so a broken `Clear()` fails no production Run. Forward-Only's pass-3 borderline, routed to C: `Initialize()` creates the engine and calls its `Reset()` (`BrowserGpuTransport.cs:29`, `(_engine ??= new()).Reset()`), so in production the four Clears act on a fresh engine's empty stores. The live halves are now observed on a reused engine by the law harness (pass-3 G2d, below). The kept halves (a `Keep()`-ed copy forgotten at Clear) stay built: `CarriedStateRollbackTests.ResetForgetsTheKeptWarmStates`, `ResetForgetsAKeptCaptureReaction`, `ResetForgetsAKeptDeparture` and `ShaftPaidJetAllowanceTests.ClearForgetsAKeptAllowance`. Owner ruling, 17 December 2026 ("Keep until C"): `ResetForgetsAKeptCaptureReaction`, new in pass 3, is an owner-approved exception kept built until C rules on the transport's Reset of a fresh engine; this test and the three older kept-Clear Facts then go with that ruling.
  - Live-Clear halves on a reused engine (pass-2 repair T5 and pass-3 G2d, 16 December 2026; `LawWorld.Step(engine:)` resets a reused engine, `WorkshopPhysicsLawTests.cs:547`): each Run stages the state, resets the engine mid-Run and compares the next ticks with a fresh engine, with a control that the staged state was non-zero. Chamber departures: `FiniteWorkActuatorRowTests.ResetEndsADepartureAndTheNextRunFires` (`FiniteWorkActuatorRowTests.cs:442`, `:444`). Warm store: `CarriedStateRollbackTests.AResetForgetsTheWarmStoreASlidingBallLeftOnItsBelt` (`CarriedStateRollbackTests.cs:368`, controls `:363-365`; predicted gap 3.4 × 10⁻² m/s). Capture reactions: the Reset phase of `ACaptureReactionLeavesNoDiscardedTickKeepsACommittedOneAndEndsAtReset` (`:269-270`, control `:265`; gap 4.17 × 10⁻³ m/s). Shaft allowance: the Reset phase of `ShaftPaidJetAllowanceTests.AShaftPaidJetSpendsOnlyItsShaftsPreviousSubstepAndItsAllowanceExpires` (`ShaftPaidJetAllowanceTests.cs:267`, control `:265`; gap 4.17 × 10⁻³ m/s). The built live-Clear assertions are deleted with these covers; the kept-half tests keep only their after-`Discard()` assertions.
  - A no-op `Keep()` (pass-1 repair T7, pass-2 repairs B1-B3 and pass-3 G2a, 16 December 2026; owner decisions "Build them now in A" and "Fix (1) and build (2) now"):
    - shaft allowance: observed by `DeviceDiscardRetryTests`' driven Windmill phase (phase 5; predicted gap 3.1 × 10⁻² rad/s); `ShaftPaidJetAllowanceTests.AllowancesKeep…` is deleted.
    - chamber departures, Keep and the restore of a departure the discarded candidate ended: RESOLVED (B3). The Cannon rig (95 J, 60 W, 0.1 s clock) has a keep phase whose staged tick R + 12 ends the R + 11 departure inside the candidate (observed: tick 204 Departing, tick 205 Busy with the chamber Loading; the retry reads Busy). Covers `DeviceDiscardRetryTests.cs:481` (keep control) and `:485-486` (the retry's request result equals the fresh Run's); the built Keep/Discard theory is deleted.
    - warm values, Coulomb blocks: RESOLVED (B1). `DeviceDiscardRetryTests.ADiscardedRollingTickRetriesFromTheKeptWarmValues` (forward and reversed declaration order, pass-3 F4) rolls the sphere-only Bowling ball on the driven Conveyor for 225 ticks (predicted no-op-Keep spin gap 1.47 × 10⁻² rad/s, 4.1 × the 3.57 × 10⁻³ rad/s bound; observed spin 3.83 rad/s against 3.7 predicted). Covers `:533` (no-op Keep: the retried spin) and `:529` (a Keep that drops the live values: the sticking control); the built Coulomb-block assertions are deleted. The Basketball was avoided because of its seam collider (`#basketball-seam-flush`).
    - warm values, exact rows (active set and bound side): kept in `CarriedStateRollbackTests.TheTableKeepsACommittedTicksWarmValuesAndRollsBackADiscardedOnes` on a coordinator ruling, reported to the owner (pass-3 G2e, EF3-1) and kept built by the owner's ruling of 17 December 2026 ("Keep the built test"), with its reason stated in the test. The stated condition: an exact row's kept warm state is only the exact solve's starting working set (`SubstepPasses.cs:458-460`, `IslandKernel.cs:207-211`); a converged solve returns the unique minimiser from any start (`ExactRowSolver.cs:962-1003`), and the stop rule restarts cold (`:1455-1458`); so a wrong or missing Keep can change a result only by moving a solve across its work cap or into a stall.
    - capture reactions, Keep and Discard: RESOLVED (pass-3 G2a). The pass-2 reasoning was wrong (R4): the windmill's rotor is a dynamic body whose hinge absorbs the reaction's non-axial part, and a capture whose source rides a dynamic body passes its reaction to that body. `CarriedStateRollbackTests.ACaptureReactionLeavesNoDiscardedTickKeepsACommittedOneAndEndsAtReset` (forward and reversed) admits a LawScene into `BrowserGpuTransport`: a 1 kg cart on a frictionless guide carries the store-paid source (2 N, 5 m/s) blowing a 1000 kg·m² capture rotor 2 m away. Covers `CarriedStateRollbackTests.cs:245` (a discarded tick's retry equals the fresh Run, control `:244`) and `:254` (a kept tick's retry equals the fresh Run, control `:252`; predicted gap 4.17 × 10⁻³ m/s against the 10⁻³ m/s bound); the built Keep/Discard theory is deleted.
  - Resolved by sub-slice A's pass-1 repair P1 (16 December 2026; Forward-Only finding FO-1): `BeginRowTick` rebuilds the ContactWork release reader every tick (`LoadContactWorks` clears and reloads it, committed occurrences come only from the device's committed interactions, `BeginTick` clears the tick's releases), so `ContactWorkReleases.Discard`, its call in `DiscardCarriedState` and the engine `Reset()`'s `_contactWorkReleases.Clear()` were a second mechanism and are deleted, with the `(1f, true, true)` row of `ContactWorkReleaseReaderTests.APairReleasesOncePerTick…`. The Run-level observable is `DeviceDiscardRetryTests`' Bumper rig: a leaked discarded occurrence would leave the retried landing its bounce alone, at most 0.85 × 6.3 m/s = 5.3 m/s, against at least 0.95 × 8 m/s.
  - ContactWork reader rows (pass-2 repair B6): the zero-impulse re-release is RESOLVED by the Run `ContactWorkKickTests.AReleaseWhoseContactCarriedNoImpulseFiresAgainInTheSameTick` (observed: release rows at substeps 153 and 154, Paid at tick 39, ordinal 155; cover below), and the `(0f, true)` row is deleted. Pass-3 F3 and F4, as revised by pass 4 (S1, the owner's setup-preconditions rule): the Run's labelled preconditions are at least two release rows, all in the occurrence's tick, at least one before the landing substep (`ContactWorkKickTests.cs:251-255`), and its outcome is the Paid occurrence, the 6 m/s leave and the debit of that launch (`:256-259`), in one declaration order since sub-slice C (one dynamic body). The rest of the built Fact is RESOLVED by pass-3 G2b and G2c, and `ContactWorkReleaseReaderTests.APairReleasesOncePerTickOnceItsContactCarriedImpulse` is deleted: the after-impulse half by `ContactWorkKickTests.APairReleasesOncePerTickThoughItsKickedTargetClosesOnTheOwnerAgain` (the kicked ball drifts into the owner's wall collider and closes on it again within the tick, a labelled precondition, `:320-322`; a second release would cost the store about 30 J more, `:327`, and kick the ball off the wall at about 6 m/s, `:328`; one charge, `:326`), the corner half by `AFlatBoxLandingOnSeveralPointsOfOnePairReleasesOnce` (four closing points of one pair in the landing substep, a labelled precondition, `:372`; a release on each point leaves the occurrence a quarter of the charge, failing the debit against the observed launch's charge, `:376`, and the store's fall against the debit, `:377`). The pass-3 release-row outcome assertions (`:264`, `:317` at `fb86939c`) were removed in pass 4 under the owner's rule; the covers above replace them (run log E14).
- owner: test-quality-cleanup sub-slice C, to triage under the Forward-Only rule the stores' Reset-time `Clear()` on a fresh engine (the borderline above) and the kept-half Clear tests (the owner's "Keep until C", 17 December 2026). The exact rows' warm `Keep()` stays built by the owner's ruling (G2e, 17 December 2026). Any production removal, if confirmed, needs its own engine-tier slice.
- decision (sub-slice C, decided 19 December 2026 by implementer under owner delegation; [C's contract](spec-test-quality-cleanup-c.md)): the engine's `Reset()` was a second mechanism. Its only production caller was transport Initialize on a fresh engine, and a real Reset re-admits the construction into a fresh engine, so `WorkshopPhysicsEngine.Reset()`, its call in `BrowserGpuTransport.Initialize`, `WorkshopDynamicBvh.Reset()` and the four stores' `Clear()` are deleted, with the law harness's reset of a reused engine (`WorkshopPhysicsLawTests.cs:547` at the baseline). The kept-half Clear tests (`ResetForgetsTheKeptWarmStates`, `ResetForgetsAKeptCaptureReaction`, `ResetForgetsAKeptDeparture`, `ShaftPaidJetAllowanceTests.ClearForgetsAKeptAllowance`) go with the mechanism; the owner's "Keep until C" exception ends. The reused-engine Runs and phases above (the live-Clear halves) go too: what they observed, Reset forgetting each carried state, is observed through the one remaining mechanism by the Reset phase of `DeviceDiscardRetryTests.ADiscardedTickLeavesNoCarriedStateInItsRetry` (`DeviceDiscardRetryTests.cs:462-467`: Reset then replay against a fresh Run on the driven Conveyor's warm store, the driven Windmill's shaft allowance and capture reactions, the Cannon's departure and the Bumper's occurrence, both declaration orders).
- status: closed by C (the engine `Reset()` and every `Clear()` deleted); kept built by owner ruling: the exact rows' warm state; closed: the ContactWork reader's per-tick rebuild and all its rows, the shaft allowance's `Keep()`, the warm Coulomb blocks' `Keep()`, the chamber departures' `Keep()`, the capture reactions' `Keep()`/`Discard()`, and the live halves of every `Clear()`.

<a id="capture-reservation-split"></a>
### Capture reservation split by Run (test-quality-cleanup A, pass-1 repair T6)

- source: sub-slice A's pass-1 repair T6 (16 December 2026): the built `ACaptureRowTowardANegativeTarget…` lost its energy-term and bound-side assertions to the Run row now `RotaryCaptureRowTests.AnApproachingNozzlesRowIsBoundByItsEnergyTermTowardANegativeTarget` (`RotaryCaptureRowTests.cs:338` since sub-slice C, in both declaration orders; pass-2 repair T8 split it from the root-branch Fact) and was kept, trimmed and renamed, for its reservation split alone.
- summary: `DriveLedgerResolutionTests.ACapturesReservedShareIsSplitOverItsSourcesPayersByTheirOffers` (built table) asserts that a rotary capture reserves its share λ_cap·(|Ω| + ε_v) from its driving sources' payers in proportion to their offers (3 : 1; defect 1 : 1). No Run observes it: `RotaryAirflowRuntimeTests.TwoLoadedRotaryBranchesPayOnlyTheRowsShaftWorkFromOneStoreAndCoastAfterDepletion` pays both sources from one store, so the whole share lands on one payer whatever the split, and per-source debits are split by offer at the charge (`DriveLedger.Pay`), not by reservation (its `:316` would not fail on a 1 : 1 split). Exit: a Run rig with one capture driven by two sources on separate stores, the smaller store holding barely more than its source's offer, and a second consumer on that store (a linear cargo branch of the same source or another store-fed jet) drawing on the store's unreserved balance; a 1 : 1 split over-reserves that store and starves the second consumer, or lets it overdraw. The Run asserts each store's debit and the second consumer's work, the 1 : 1 gap predicted before the first run and the tolerance inside half of it. C confirms the gap is gameplay-visible before deleting the built case; if no rig shows a gap, C records the reservation split as having no gameplay outcome and deletes the built case under the guidance's rule 4.
- resolution (pass-2 repair B4, owner decision "Build them now in A", 16 December 2026): the suggested second consumers cannot see the split. A second store-fed jet takes its share (`ShareAirflowStores`), a linear receiver's allocation is reserved (`ReserveOtherReceivers`), and the reaction pair budgets on the unreserved balance less the offers, all in L2S, before L4 reserves the capture's share. A `ContactWork` kick splits its store's unreserved balance at L7 (`ResolveKicks`), after L4, so it is the second consumer. The Run `RotaryCaptureRowTests.ACapturesSmallerStoreKeepsForAKickOnlyWhatItsOfferDoesNotReserve` (`RotaryCaptureRowTests.cs:573`, assertions `:581`-`:585` since sub-slice C) drives one capture from two stores, 18 N : 6 N and a 12 N : 12 N control (the same 0.2 J reservation). Its kick on the small store (0.15 J) is partial, spending what the capture's reservation leaves. Since pass 4 (S4) the Run compares the observed launches, not a reservation rebuilt from production formulas: the 18 N : 6 N kick launches the ball 0.625 m/s faster than the control's, ±0.07 m/s (observed in pass 3: 1.154 and 0.529 m/s; a 1 : 1 split or no reservation gives 0, a reservation of the offers' energy 0.781 m/s, one of λ_cap alone 0.078 m/s). The small store pays its kick's debit (57.7 mJ), and the large store under 5 % of it (0.32 mJ observed). The built case is deleted with that cover (T0: the small payer's reserved share, seen as what its kick can buy; fails on the 1 : 1 defect).
- owner: test-quality-cleanup sub-slice A (pass-2 repair B4).
- status: resolved.

<a id="law-harness-supply-per-tick"></a>
### Code slice `law-harness-supply-per-tick` (owner decision, 18 December 2026)

- source: test-quality-cleanup sub-slice A, the narrow re-review of candidate `443c06b8` (`.tools/tqc-a-review/triage-p5.md`). The owner decided "Delete run; harness fix next" (18 December 2026, AskUserQuestion relayed by the coordinator).
- divergence: the law harness resolves the supply routes once per Run. `LawWorld.Step` builds its tick inputs once, before the first tick (`CuriousContraptions.tests/WorkshopPhysicsLawTests.cs:551`, from `Inputs(supplied)` at `:517-527`, which reads `SupplyRoutes.Paying`). The device composes them on every Advance (`CuriousContraptions.Simulation/WorkshopGpuDevice.cs:186`, `TickControlComposition.Compose`), and there a source whose `Remaining` is 0 closes no route (`engine/gpu/SupplyRoute.cs:374`). The design's rule is that a source with no balance left closes no route ([Multi-Domain §1, which sources pay a drive](../../docs/design/multi-domain-simulation.md#drive-sources)). In the harness, a source that runs dry during a Run stays on its drive's paying list.
- consequence: any law Run in which a battery runs dry may assert behaviour that only the harness has. A's pass-4 follow-up Run `DriveSourceSplitTests.ADriveWithOneSpentLaneDrivesOnItsOtherLaneAlone` was such a Run and is deleted (run log E17). Its gameplay behaviour, a drive paid whole by its one charged source while the other is empty, is the device Run `DriveRequestSplitTests.AnEitherGateFedByTwoBatteriesIsPaidByBothByTheirRatings` (its `secondCharged: false` row). That row starts with the battery already empty: no Run watches a battery run dry partway through.
- owner ruling (19 December 2026, AskUserQuestion relayed by the coordinator, "Hand both to harness slice"): sub-slice A's two remaining STOPs (run log E18, M1 and M3) are this slice's work. It must do both:
  - (a) stage a battery running dry mid-Run, for example with a loaded drive, and assert that once it is empty it is debited 0, its route closes and the drive's other source pays the whole work. Evidence that the two-battery rig cannot show it (run log E18, M1; raw output `.tools/test-quality-cleanup-evidence/p9-observe-drain.log`): on `DriveRequestSplitTests.AnEitherGateFedByTwoBatteriesIsPaidByBothByTheirRatings`' rig the free-running Motor, after its tick-1 spin-up, takes only its bearing friction, 2.5 mJ a tick; a 60 W battery below its 0.5 J tick allowance offers its balance, L8 settles by offer, and the balance decays geometrically, never reaching 0 (the route opens only at `Remaining` exactly 0, `engine/gpu/SupplyRoute.cs:374`). Observed over 120 ticks:

    | Charge | Tick 1 work | Tick 1 debits (120 W : 60 W) | Later ticks (work; 120 W : 60 W) | Remaining at tick 120 |
    |---|---|---|---|---|
    | 0.6 J | 0.524 J | 0.350 : 0.175 J (2 : 1) | 2.5 mJ; 1.75 : 0.75 mJ at tick 2, 1.86 : 0.64 mJ at tick 120 | 0.343 J |
    | 0.12 J | 0.524 J | 0.468 : 0.056 J | 2.5 mJ; 2.35 : 0.15 mJ at tick 2, 2.39 : 0.12 mJ at tick 120 | 0.048 J |

    On friction-only ticks "the other source pays the whole work" and "it pays two thirds" differ by about 0.8 mJ, inside that Run's 1 mJ + 10 % tolerance, so the staged rig needs ticks of tens of millijoules or more after the drain (a loaded drive), or another observable, for that assertion to discriminate.
  - (b) moved to `#engine-drive-source-settlement` (coordinator, 19 December 2026), and settled by sub-slice C (coordinator decision, 19 December 2026): the built spent-lane row of `RowDebitTests.EachChargedRowRecordsItsOwnDebitAndOtherRowsNone` (now `AStorePaidDrivesDebitIsItsStoresAndEqualsItsCharge`) is deleted with its unreachable case, and the "off drive" clause of Multi-Domain §1 with it: at Resolve a lane's grant is zero only for a source with no balance, which closes no route, and with G_rem deleted (`#substep-grant-remainder`) a lane holds grant/N in every substep, so a drive's lanes are never spent within a tick. `BudgetResolver.Delivers` stays (reported to the coordinator under the instruction's STOP condition): its no-payer branch (`BudgetResolver.cs:62`) is one test with no drive-only part, reached by the kept store-paid branch when a store fails the payable test and by rotary capture rows, whose payers are their sources' (a shaft-paid source's grant holds 0 in a Run's first substep, `WorkshopPhysicsEngine.RowAirflow.cs:207-208`; a capture above cut-in may get no consumer, `AirflowStep.cs:94`).
- fix: the harness composes each tick's inputs from the committed world through the device's composition (`TickControlComposition.Compose`), every tick, with stated harness inputs where the device reads its activation network (coordinator decision, 19 December 2026, planning review item 1). There is no second rule and no harness-only path.
- checks: list the law Runs in which a source's `Remaining` reaches 0 during the Run, and rerun them on the corrected harness; a Run whose outcome changes is reported with its gameplay reading.
- planning finding ([contract](spec-law-harness-supply-per-tick.md), run log E3): neither (a) nor (b) can be staged as ruled under the current engine. A battery paying a drive lane never reaches the exact-zero balance that opens its route (it decays to f32 dust, 1.4 × 10⁻⁴⁵ J, and stays there); a nearly empty high-rated battery stalls a drive beside a full one (split-600); the spent-lane case is reachable only through that dust, which corrects the claim in (b) that a lane's grant is zero at Resolve only for a source with no balance.
- reassignment (coordinator, 19 December 2026, under the owner's delegation of 19 December: "wherever possible, choose your recommended path"): the 19 December ruling's (a) and (b) move to the slice where they can be staged; nothing is dropped. (a)'s drain half (a battery reaching empty mid-Run is debited 0 and its route closes), (b), and (a)'s "the other source pays the whole work" with the split-600 stall go to [`engine-drive-source-settlement`](#engine-drive-source-settlement) (first assigned to two slices, `engine-source-empty-threshold` and `engine-drive-unmet-share-resplit`, merged by the coordinator in this slice's review round 1). This slice keeps the harness parity fix (D1, D3) and its parity acceptance. The owner will be told.
- place: the code slice immediately after test-quality-cleanup sub-slice A publishes, before `engine-drive-source-settlement` and `basketball-seam-flush` (owner decision, 18 December 2026; coordinator decision, 19 December 2026).
- owner: this slice. Escalation: the coordinator.
- status: done, published `50452205` on 19 December 2026 (per-tick composition, A1, A1d, H1, H2; re-scoped to parity at its planning STOP; receipt in the [contract](spec-law-harness-supply-per-tick.md)).

<a id="engine-drive-source-settlement"></a>
### Engine slice `engine-drive-source-settlement` (coordinator decisions O1 and O4, 19 December 2026)

- merged (coordinator decision, 19 December 2026, under owner delegation, in `law-harness-supply-per-tick`'s review round 1): this slice joins the two engine slices first planned as `engine-source-empty-threshold` (O1) and `engine-drive-unmet-share-resplit` (O4). Both change the same rule, which sources pay a drive and how much ([Multi-Domain §1](../../docs/design/multi-domain-simulation.md#drive-sources)), and their acceptance Runs share a rig (two sources on an Or gate driving one revolute drive). Both rules, all their evidence and both takeovers from `law-harness-supply-per-tick` are kept below.
- source: `law-harness-supply-per-tick` planning questions O1 and O4, each decided (i) by the coordinator under the owner's delegation of 19 December 2026 ([contract](spec-law-harness-supply-per-tick.md), Spec Change Log; run log E3).
- rule 1 (O1, when a source is empty): an electrical source whose committed balance is below its minimum payable work, 2⁻¹⁸ of its capacity, closes no route, offers nothing and reads unavailable: the store payable test (`StorePayable.Payable`) applied to sources by capacity. Today the code reads "a source with no balance left closes no route" ([Multi-Domain §1](../../docs/design/multi-domain-simulation.md#drive-sources)) as exactly 0 (`engine/gpu/SupplyRoute.cs:374`, `CuriousContraptions.Abstractions/PhysicsElectricalRead.cs` `Available`, the source offer in `CuriousContraptions.Simulation/WorkshopPhysicsEngine.Supply.cs`). Multi-Domain §1 states the rule in this slice; one rule for routes, offers and the read, no second test.
- rule 2 (O4, the unmet share): a drive's request is split over its closed sources in proportion to their rated power ([Multi-Domain §1, which sources pay a drive](../../docs/design/multi-domain-simulation.md#drive-sources)); the part of a lane's share its source cannot offer is re-split over the drive's other closed sources by rating, up to each one's offer. Multi-Domain §1 states the rule in this slice, in terms of sources only (no element names); the rating split stays the one rule, applied again to the unmet part at the tick's request split. The amendment is reconciled with the drive ledger's "L4 never re-splits a grant; what L4 splits is a paying store's balance" ([Multi-Domain §1, drive ledger](../../docs/design/multi-domain-simulation.md#drive-ledger)): the re-split happens when the tick's grants are made, before L4, so L4 still never re-splits a grant.
- rationale: rule 1, a battery stuck at f32 dust and never treated as empty is not play behaviour; a lamp bound to `CommittedSupply` would read charged and the battery's rated share of a shared drive stays reserved. Rule 2, a nearly empty high-rated source stalling a drive that has a full source beside it reads as a bug to a player.
- evidence, rule 1 (`law-harness-supply-per-tick` run log E3, law Runs on the unchanged harness; battery A beside battery B 120 W / 1000 J on an Or gate driving a 6 rad/s, 20 N·m revolute drive on a 0.6 kg·m² rotor against 15 N·m friction; fan 48 W): drive-only A (60 W, 2 J) decays to 1.4 × 10⁻⁴⁵ J by tick 120 and is debited 0 thereafter with its route closed; a fan alone drains A to exactly 0 at tick 6; fan and drive together reach exactly 0 by tick 90 only by f32 underflow; with a 600 W, 1 J battery and a fan, A holds 14.9 µJ at tick 75, 2.0 µJ at tick 90 and 3.4 × 10⁻¹⁵ J at tick 240.
- evidence, rule 2 (`law-harness-supply-per-tick` run log E3, split-600: source A 600 W / 1 J and source B 120 W / 1000 J on an Or gate, the drive and rotor above): the rotor peaks near 1 rad/s at tick 15 and stops by tick 45; from then on both sources are debited 0, A holding 10.7 mJ and B about 1000 J. B's rated share of the 3.33 J request is 0.556 J a tick, a cap of about 11 N·m at the 6 rad/s target, below the 15 N·m friction; B alone would offer min(1 J, 3.33 J) = 1 J, enough to run.
- takes over from `law-harness-supply-per-tick`, for rule 1: (a)'s drain half: stage a source on a drive's PowerIn lane, beside a charged source, reaching empty mid-Run on a law Run, and assert that from the next tick it is debited 0 and its route closes (a gate-condition source, as in `law-harness-supply-per-tick`'s parity Run, does not close this case: it pays no drive); and (b), settled by sub-slice C before this slice (coordinator decision, 19 December 2026; [`#law-harness-supply-per-tick`](#law-harness-supply-per-tick) item (b)): the spent-lane row of `RowDebitTests.EachChargedRowRecordsItsOwnDebitAndOtherRowsNone` is deleted with its unreachable case, since with G_sub = grant/N a closed lane holds a positive share in every substep; nothing of (b) is left for this slice.
- takes over from `law-harness-supply-per-tick`, for rule 2: (a)'s "the drive's other source pays the whole work", and the split-600 stall as its acceptance Run (the rotor runs at its target on B while A is nearly empty).
- checks: probe rule 1's reach before planning approval: `CommittedSupply`, the ElectricalPowered event, oscillators, airflow, storage lanes and every device Run, with each changed outcome reported with its gameplay reading; `DriveLedgerGrantTests.AnEmptyingSourceIsNeverOverdrawn` (its source ends at 9.13 × 10⁻⁷ J, below 0.5 J × 2⁻¹⁸) is predicted to pass with its route opening early. The parity Run of `law-harness-supply-per-tick` and its device row (`DriveRequestSplitTests`) key their tick k to the condition source's committed `Remaining` reading exactly 0; under the threshold the route opens earlier, so their trigger is restated to the source reading unavailable. For rule 2, rerun the law and device Runs with shared drives (`DriveRequestSplitTests`, `DriveLedgerGrantTests` and every Run with two or more paying sources), each changed outcome reported with its gameplay reading. Also check (`law-harness-supply-per-tick` review round 1, F1) that none of the engine-input fixtures that hold storage routes or airflow enables by construction, `AirflowSupplyIntegrationTests:28-29` and `:73-75` and `WorkshopPhysicsEngineTests.StepWorld` (`:559-561`), is meant to show device supply behaviour; one that is moves to composed inputs.
- place: after `law-harness-supply-per-tick`, whose per-tick harness its law Runs need, and before `basketball-seam-flush`. Rule 2's re-split relies on rule 1's empty test, so rule 1 lands first inside the slice. Tier: engine.
- owner: this slice. Status: done: published `5dde23ad` (19 December 2026; SnapshotApproval Pass, merged with main `1571fbb9` at the publication token; receipt in its [contract](spec-engine-drive-source-settlement.md)): both rules stated in Multi-Domain §1 ([empty source](../../docs/design/multi-domain-simulation.md#empty-source), [unmet share](../../docs/design/multi-domain-simulation.md#unmet-share)) and implemented; the device split-600 Run uses the weakest Motor (contract P6). Next in the engine queue after it: [`#capture-reaction-exact-rating`](#capture-reaction-exact-rating).

<a id="capture-reaction-exact-rating"></a>
### Engine backlog `capture-reaction-exact-rating` (coordinator, 19 December 2026)

- source: test-quality-cleanup sub-slice C, triage R4 probes ([contract](spec-test-quality-cleanup-c.md), Spec Change Log; run log E12).
- defect: an electrically fed jet rated exactly at the power it delivers (force × flow speed) gives a rotary capture zero reaction. The capture's offer on its payer, allocation × flow speed, takes the electrical lane's whole substep grant (power rating × h), and the reaction pair draws only on what the payer has beyond the captures' offers, so `ApplyCaptureReaction`'s pair budget is 0 (`WorkshopPhysicsEngine.RowAirflow.cs:278`) and the nozzle never recoils.
- gameplay reading: a fan blowing on a windmill never feels the push-back; a fan on a cart pointed at a windmill does not roll back.
- rig: the R4 probe, the cart rig of `RotaryCaptureRowTests` with the rotor held at 0 rad/s and its jet, 2 N at 5 m/s rated 10 W, fed through a supply route by a 100 W, 1000 J source: the cart gains no momentum and the source debits nothing in any tick. Rated 20 W, the same jet recoils at 16.7 mN·s a tick (`AResumedJetsRecoilStartsOneSubstepAfterIt` rates it so).
- owner: the engine queue, after [`engine-drive-source-settlement`](#engine-drive-source-settlement): slice `engine-capture-reaction-exact-rating` ([contract](spec-engine-capture-reaction-exact-rating.md)). Status: done, published `678536b9` (20 December 2026; receipt in its contract). The pair stays bounded by the row's unspent share (ruling E-2) and is now paid from its own capture's offer: each driving source's budget is its unspent part, at most its offer to the capture this substep, and the pair's work is taken off that offer before L4 ([Multi-Domain §4, Rotary Capture, Reaction](../../docs/design/multi-domain-simulation.md#rotary-capture-one-mechanism)). The R4 rig rated 10 W now recoils 12.5 mN·s in tick 1 and its source pays the cart's kinetic energy; `AResumedJetsRecoilStartsOneSubstepAfterIt` is back at the authored 10 W.

<a id="basketball-seam-flush"></a>
### Code slice `basketball-seam-flush` (owner instruction, 16 December 2026)

- source: test-quality-cleanup sub-slice A, pass-2 repair B1. The warm-store Run rig avoided the Basketball because its seam torus (outer radius 0.35 m against the 0.34 m sphere) touches the belt. The owner ruled: "the basketball shouldnt have an external seam, its a cosmetic thing only, not a phyiscal property of the ball".
- summary: the Basketball (CAT-001) carries its seam as a solid hollow-torus collider standing 1 cm proud of the ball (`docs/planning/elements/CAT-001-ball.md:46`, `:127`, `:136`). Under the owner's ruling the seam is a marking only. Scope:
  - remove the seam torus collider and print the seam flush with the sphere, as art only. This follows owner decision 24i for the Tennis ball's seam (printed flush, no collider) and `spec-face-markings-flush.md`;
  - update the declared inertia and mass if the compound includes the seam;
  - update every test and spec that relies on the seam standing proud:
    - `spec-10-5-trampoline.md` (the 2.5 cm wall-mount gap, `:993`);
    - `VisibleSolidColliderTests` (the seam assertions at `:140`, the 0.35 m clearance at `:1114`, the sphere/seam union ramp case at `:1443`-`:1467`);
    - the airflow-receiver self-shadowing note (`#airflow-receiver-self-shadowing`, lines 274-277 of this file);
    - the epics lines and `spec-engine-hollow-shapes.md` lines (`:70`, `:81`, `:254`) that keep the seam as a required collider;
    - the CAT-001 element record and every other test or document that names the seam collider. Find them by grep when planning; this list is not exhaustive;
  - in planning, check the Baseball band (`spec-repair-baseball-el-239.md`, decision 4) against the same rule. If the band is not a printed marking, ask the owner.
  - Forward-only: the seam collider and its node are deleted, with no alias, mode or second rule.
- place: the code slice after `law-harness-supply-per-tick` (owner decision, 18 December 2026) and the engine slice `engine-drive-source-settlement`; before test-quality-cleanup sub-slice B. Putting the engine work ahead of this one is the coordinator's decision of 19 December 2026 under the owner's delegation, not the owner's order (the owner was told in the coordinator's chat update of 19 December 2026; first planned as two slices, merged by the coordinator in `law-harness-supply-per-tick`'s review round 1): both rules fix gameplay defects found by `law-harness-supply-per-tick`'s probes (a battery that never empties; a near-empty high-rated source stalling a drive beside a full one), and both test through the harness that slice corrects.
- owner: this slice. Escalation: the coordinator.
- status: **done (19 December 2026).** Published `e1a1d23f` (SnapshotApproval Pass; receipt in [spec-basketball-seam-flush.md](spec-basketball-seam-flush.md), with the contract and decisions). Its round-3 follow-up (Low findings G1, G2 and H1) merged with main `5286d0ab` once at the coordinator's publication token and published at `3490ff09` (SnapshotApproval Pass; receipt in the contract). The seam collider and its node are deleted; the seam is a flush printed band. The Baseball band stays a proud physical band: the owner chose it explicitly on 21–22 November 2026 (`spec-repair-baseball-el-239.md:137`, coordinator decision 36; geometry its decision 4), and the coordinator ratified keeping it on 19 December 2026 under owner delegation. No owner question is open.

<a id="initial-overlap-refusal"></a>
### Code slice `initial-overlap-refusal` (coordinator ruling, 13 December 2026)

- source: ENGINE-ROW-KERNEL C2i (run log E45, `run-logs/spec-engine-row-kernel.md`): `DrivenSurfaceBindingTests.TwoDrivenFacesContributeTheirRelativeMotion` stacked two driven beds whose rotor discs were admitted 130 mm inside each other; pushing that overlap out tipped, lifted and drove the carrier (with the upper rotors' colliders disabled the carrier held still, flat, with no energy gain). The fixture was corrected in that slice; the engine's admission is this slice's.
- summary: [Scene Graph & Compilation](../../docs/design/scene-graph-and-compilation.md) ("Building Edits & Initial Overlap Rejection") requires initial interpenetration between dynamic payloads (`0.1 mm` placement tolerance) to reject atomically; the engine admits it (130 mm between dynamic hinge bodies of two parts in that fixture). Scope: implement the refusal at admission as the design states, with a typed `AdmissionRefusal` reason; fix every fixture, lesson or authored content it refuses, each by correcting its placement, never by an exemption.
- place: the code slice right after `engine-row-kernel`, before `test-quality-cleanup` (sprint key `initial-overlap-refusal`).
- owner: this slice. Escalation: the coordinator.
- status: done; published at `fcb52bda` on 15 December 2026 ([contract and receipt](spec-initial-overlap-refusal.md#publication-receipt--15-december-2026)). The three follow-ups its first candidate raised (coincident sphere centres, the Hollow SDF §1 refusal name, a direct case of two moving bodies pushed apart) were resolved in the slice by the coordinator's rulings of 13 December 2026 (ruling 45 names the refusal; contract Spec Change Log 2).

<a id="hollow-pair-tunnel-scope"></a>
### Hollow pairs in `ENGINE-TUNNEL-QUALIFICATION` (initial-overlap-refusal, review pass 5)

- source: initial-overlap-refusal's thin-wall drops (`ThinWallHollowContactTests`; contract Spec Change Log 10, run log E17). The fastest row closes two `1/256 m`-walled tubes end on at 50 m/s, the most one energy source plus a fall through the bench volume gives (each part at 25 m/s: the springboard's 24 J given wholly to the 0.15 kg baseball, then a fall through the bench volume's 9.46 m under the 16 m/s² combined field bound), and holds. A heavier part can pass a lighter one more speed in a collision; that is not counted.
- summary: hollow pairs closing above 50 m/s, up to the §7 Tunneling row's 64 m/s, are unproven, as is a thin wall landing end on more than half a wall deep, where the pair has no contact today ([Hollow SDF Geometry §3](../../docs/design/hollow-sdf-geometry.md#pair-rules), hollow–hollow limits). So is the Push face's limit: nearly dependent rows with disagreeing targets can move a body further in a substep than their targets allow ([Solver Annex](../../docs/design/physics-core-and-soa.md#solver-annex), limit of the Push face); they were not observed in the measured thin-wall hollow drops with the two thin-wall rules. So is a solid partner pressed into two opposed regions of a `1/256 m` hollow collider at once, with both regions loaded: a plane, box or cylinder partner keeps main's four-point reduction, no measured scene has shown it drop a loaded region, and the bore rows in `ThinWallHollowContactTests` do not test it, since the reduction always keeps one point in each end region (initial-overlap-refusal, review pass 7). So is the coincident reading: two identical hollow colliders on one pose read no depth through their own pair, so admission does not refuse that start through it; no Run starts from it while every `Dynamic` body that declares a Tube, Frustum or Torus collider also declares a solid collider enclosing part of it deeper than the 0.1 mm placement tolerance (two such bodies then refuse through each hollow collider and the other's solid, measured for two weights with coincident hook rings; `CatalogueIntegrationTests.GuardEveryMovingHollowColliderIsEnclosedByASolidColliderOfItsBody` enforces the precondition on the committed bundle), and it must be refused or shown to separate before a `Dynamic` body declares a hollow collider without one.
- place: `ENGINE-TUNNEL-QUALIFICATION`'s contract ([epics](../planning-artifacts/epics.md#story-engine-tunnel-qualification-tunnelling-envelope-for-every-shape)), which now names these scenarios.
- owner: `ENGINE-TUNNEL-QUALIFICATION`. Status: backlog.

### Bars and sheets through a 5 cm tube wall at 25 m/s, in `ENGINE-TUNNEL-QUALIFICATION` (lesson-goal-hotfix, 25 December 2026)

- **source:** a native probe on `e978afb8`, 288 runs of 1 s: a bar (5 cm), plate (25 cm) or sheet (4 cm) falls onto a fixed lying tube of radius 0.7 m with a 5 cm wall, or the tube falls onto one of them; 1 kg at 0, 5, 12 and 25 m/s, 50 kg at 0 and 12 m/s.
- **summary:** three of the 48 runs at 25 m/s end wrong, each with 1 kg and 5.2 cm of way in one substep: a bar along the tube stays in its wall; a bar turned 20 degrees goes through into the bore; a tube that falls on a sheet along it stays there with its wall pierced. Up to 12 m/s none stays in the wall or passes it. The step being longer than the wall is thick is the likely cause, not a proven one.
- **also open:** the runtime's contacts and admission's candidates come from one `HollowContactQuery.Collect`, which finds no penetrating contact for a wall already straight through a tube. Admission has its own surface search for that state now, the runtime has not. No probe run reached the state from outside.
- **not tried:** a motor or pusher that presses with force, a torus, a frustum, other wall thicknesses.
- **owner:** `ENGINE-TUNNEL-QUALIFICATION`. **Status:** backlog.

<a id="hollow-pair-unreduced-solver-load"></a>
### Solver load of unreduced hollow–hollow manifolds (initial-overlap-refusal, review pass 6, coordinator decision P6-5)

- source: initial-overlap-refusal keeps every merged candidate of a manifold between two hollow colliders (coordinator ruling 49; [Physics Core §5.2](../../docs/design/physics-core-and-soa.md#52-4-lane-narrowphase-hollow-sdfs--speculative-ccd) item 3), up to `HollowContactQuery.Capacity` points instead of four.
- summary: a lost reduction costs solver load: more contact rows per hollow pair in L3 and L6. No defined interface exposes a manifold's contact count, so no test pins it (testing guidance forbids row counts outside architecture guards).
- evidence: not measured; the slice's cost re-time on the row-kernel fixtures stayed under its cap.
- destination: the named performance qualification gate (P0-034), which profiles affected workloads, a bench of many touching hollow parts among them.

<a id="docs-planning-graph-consistency"></a>
### Follow-up documentation slice `docs-planning-graph-consistency` (owner decision 24aa, 8 December 2026)

- source: the `docs-autonomy-closure` review pass 7 and its eighth fresh-agent probe, closed by [owner decision 24aa](../../docs/planning/elements/readiness/owner-decisions-2026-11-22.md) ("Fix this set, hand rest to stories"); the unproven engine edge rules went to ENGINE-ROW-KERNEL's [planning inputs (7) to (17)](../planning-artifacts/epics.md#row-kernel-planning-inputs), and the planning-graph residue below is this slice's.
- place: the documentation slice after `test-quality-cleanup` sub-slices B–D and before EL-223 (coordinator decision O2, 19 December 2026, under the owner's delegation; sub-slice E follows the catalogue), in the [current programme](../../docs/planning/invest/vertical-delivery.md#current-programme--repairs-the-engine-programme-every-element-then-browsers) (sprint key `docs-planning-graph-consistency`); it runs no test suites ([documentation slices](../../docs/delivery-workflow.md#documentation-slices)). Line numbers are those of the pass-7 tree.
- owner of every item: this slice. Escalation of every item: the coordinator, or the owner where an item says so.
- status: **closed** by `docs-planning-graph-consistency`, published `b618463d` (19 December 2026; receipt in [the slice's contract](spec-docs-planning-graph-consistency.md#publication-receipt--19-december-2026)). Each of the 44 items (the 43 counted below and item 44, added after the count) has its disposition in [the slice's contract](spec-docs-planning-graph-consistency.md#item-dispositions): 43 are applied; item 28 is not applied, because its files (the role cards and `_bmad/custom/*`) belong to the in-flight `test-quality-cleanup` sub-slice D lane, and the rule question behind it is [an owner question](#parallel-work-rule-owner-question). The 43 items: the closure review's 41, less three moved on 8 December 2026 by the final autonomy probe (the build-auto close-note item, closed by the `_bmad/custom/bmad-build-auto.toml` fix; the per-tick work bounds and the contact-load sensor tracker row, now ENGINE-ROW-KERNEL [planning inputs (19) and (20)](../planning-artifacts/epics.md#row-kernel-planning-inputs)), plus nine items added on 9 December 2026 from the engine coverage audit by coordinator ruling (the owner's choice of that day: "gaps get owned rows"), less four of those nine resolved in docs/design by the commit "Resolve the coverage audit's gaps in the design documents" (9 December 2026) and removed from this list: thermal radiative exchange and the mass and phase-change wording, at [Multi-Domain §4](../../docs/design/multi-domain-simulation.md#4-conserved-fluid-gas-airflow--granular-subsystem) and [§7](../../docs/design/multi-domain-simulation.md#7-thermal-phase-burn--blast-engine-thermal-engine-ignition-blast); sublimation and deposition, at the [phase law](../../docs/design/multi-domain-simulation.md#phase-rows) by [owner decision 24ad](../../docs/planning/elements/readiness/owner-decisions-2026-11-22.md); and the radiation channels and steering, at [§8](../../docs/design/multi-domain-simulation.md#8-grouped-ionizing-radiation-engine-radiation--surface-treatments-engine-surface-state). Items 39 to 43 are the audit's remaining five; their line numbers are those of the tree that added them (`e58e8be0`). The audit's three gaps were story planning inputs, each resolved in docs/design by the same commit: ENGINE-RADIATION's [planning input G1](../planning-artifacts/epics.md#radiation-planning-inputs) and ENGINE-GAS-NETWORK's [G2](../planning-artifacts/epics.md#gas-network-oxidiser-species) and [G3](../planning-artifacts/epics.md#gas-network-store-fraction-lift).

1. Admission routes: EL-071, EL-076 and EL-092 to EL-095 hold shared scope-index todos (todo-199, todo-217, todo-197) like the six own-slice identities, but their cards still wait for S7, which no longer admits them; fix: state the own-slice rule for every identity whose acceptance todo is a shared scope index at [EL-223's coverage reader](../../docs/planning/elements/EL-223-passive-impact-scoop.md#el-223-coverage-reader) and delivery-batches :92 (the six as examples), and give the six cards EL-091's Status, Prerequisites and section-7 wording, EL-094's planned lead moved to its own anchor; or have S7 admit them by name.
2. Own-anchor reader change: S7a's acceptance grammar (`spec-s7-coverage-named-identity-admission.md:47`, A1, A7, Decision 1) and EL-223's coverage-reader bullet ("the first slice that binds through it") both own the own-anchor acceptance lead; fix: one owner, either S7a (delivery-batches :92 and :369 list the lead among S7's admissions, and the scope-index identities wait for S7) or the first element slice, with S7a building on its published case.
3. Fracture-fragment admission: EL-088 :102 and :153 and EL-084 :91 and :137 say S7 admits the fragments, while the S7 contract's Excluded list gives their declaration and Coverage admission to ENGINE-FRACTURE; fix: name ENGINE-FRACTURE in the four lines, link S7's Excluded list and keep S7 for the companion fish only.
4. P0-034 and P0-035 placement: engine.md's P0-035 row says LEGACY-0 only, the capability audit :13 says LEGACY-0 and CAMPAIGN, and requirements :46 and :60 disagree on P0-034; fix: one placement per ID in engine.md's [release-checklist split](../../docs/planning/invest/engine.md#release-checklist-split) (P0-032 to P0-034 at LEGACY-0 and CAMPAIGN, P0-035 at LEGACY-0, S847 at CAMPAIGN), the audit and requirements :60 aligned.
5. ENGINE-PARALLEL-ISLANDS' place: its trigger, `engine-soa-simd` missing the REQ-04 tick target at P0-034, is now checked only at the LEGACY-0 gate, after the roadmap row that holds the story; fix: decide the trigger on `engine-soa-simd`'s own measured after-figure against REQ-04, recorded in that story, or state that LEGACY-0 can reopen it and change step 4's "when all native work is finished", with ENGINE-SOA-SIMD's *Unblocks*, the PARALLEL-ISLANDS status line and the sprint-status comment aligned; escalation: the owner if the programme order changes.
6. Per-slice Chrome wording: engine.md :5 and :16, gpu-physics.md :5 and physics-puzzle-gap-audit.md :129 make actual Chrome proof a per-slice requirement, against AGENTS.md's browser exception; fix: state the required-now proof as native (real C# simulation unit and integration tests, Run/Reset and Save/Load, a negative control) and the Chrome proof as browser-phase acceptance linking the roadmap's browser phase or the release-checklist split.
7. Completion-ledger CP-03 to CP-05: still open as unpublished, though e228254a, daba83d0, 4cea6a85 and 91264972 are ancestors of origin/main and CP-06 is done; fix: close them with that evidence and recount the Commit and publication row and the totals.
8. Completion-ledger Counts paragraph: it counts DC-13 among the recount's 17 done drafted-contract rows, but DC-13 was open at `76bb6242` (93 open, 183 done there); fix: say the recount found 16 done and 72 open and list DC-13 among the closures with their intermediate counts (the final 85/191/6/282 stands).
9. Face-marks repair: it closes roadmap step 2 but has no sprint key, contract or record (`face-markings-flush`, done, covered the logic gates), and completion-ledger PD-37 reads done; fix: a sprint key (for example `face-marks-bindings-repair: backlog`) named in the delivery-batches row and step 2, and PD-37 saying the planning row is done and the repair queued.
10. EL-215 A8: no window, no rebound bound at the default stiffness, no bounded arrival speed (A1's bound holds for a 1 m drop) and no named failure; fix: the perch-release planning fixes the Pipe mouth height so the arrival is at most A1's 1 m-drop speed and the window, and A8 states the rebound bound (at most 0.05 m) and a failure (a ball rebounding off or missing the pad), or A8 is marked pending its perch-release planning input.
11. CAT-059 P5 control and P6: "does not rise above its start" with zero tolerance, where EL-196 B7 on the same rig allows 5 mm with its basis; fix: use B7's 5 mm and its basis.
12. EL-196 wording: B7's "§7" means Physics Core §7 (the 5 mm art-against-collider offset), unlinked; section 2 cites EL-199 for a maximum speed it does not state; "owns every request lane" overclaims; "that slice's record" has two antecedents; fix: link [Physics Core §7](../../docs/design/physics-core-and-soa.md#game-grade-envelope) and name its 5 mm row, cite the ROW-KERNEL bullet and CAT-042 for the maximum speed, say "a drive's request lane" and name `engine-supply-drive-demand`'s record.
13. CAT-058:34 states a measured rest position whose only source is a run log (E6 of the Balloon contract); fix: state the measured rest height and cite the test or contract, or delete the clause if no row needs it.
14. Lost refusal checks: ROW-KERNEL hands the extruded-profile and strand floors to the stories that add those kinds, but neither carries the case; fix: ENGINE-PROFILE-COLLIDER's acceptance refuses, with a typed reason, a half-depth just below 1/512 m and a width just below 1/256 m and admits each at its floor, and ENGINE-CONNECTION-MATERIALS' does the same for a solid strand radius at 1/512 m (failure: a shipped part or fixture refused at Run, or a thinner solid admitted).
15. EL-223:132: "a swing box first reaches the crossbeam at 147°" is about 146.2° continuously (146.17°, 147° at whole degrees); the ±146° guard still clears it; fix: "at about 146.2° either way (147° at whole degrees)".
16. EL-200:138: says the default Motor asks for at most 120 W, while the drive request is its rated 400.002 W; fix: restate under the drive request and ledger (a lone Motor granted the whole 1 J a tick, a grant term of 19.9997 N·m at 6 rad/s), the conclusion kept to that precision.
17. new-identities.md:41: EL-241's capability column omits ROW-KERNEL; fix: "ROW-KERNEL (drive debit), SUPPLY-DEMAND (shared source), ISLANDS-SLEEP".
18. engine-stories-index rows 1a, 10 and 10a: row 10 lacks 1a in Depends on, and row 1a's and the epics ROW-KERNEL *Unblocks* omit ENGINE-STATE-DELTAS; fix: add both.
19. invest-index.md: "62 currently authored levels" against 34 in current content; fix: restate from current content or link current-consumers.md.
20. LEGACY-0 gate lines: engine.md :16 and :31, gpu-physics.md :62 and :67, scope-corrections :100 and :135 and physics-puzzle-gap-audit :129 name LEGACY-0 without linking the split, which says every such line links it, and engine.md's delivered purge section is titled "engine closure"; fix: link the split from each line (or narrow the split's rule to the P0-034 and P0-035 gate lines) and retitle the delivered section without "engine closure".
21. vertical-delivery Reference roadmap lead and Promotion: the lead calls the CONVERT rows delivered or superseded though 6.5b to 6.5f stay in progress and name no successor, and Promotion says "Row order is the programme"; fix: limit the status claim to rows delivered or superseded and say the current programme's order is the programme.
22. delivery-batches:251: part D waits for "thirteen" engine stories; with ENGINE-ROW-KERNEL there are fourteen; fix: say fourteen or drop the count.
23. `docs/work-orders/P0-003/contract.md:3`: "the retained S002 manifest" names a file that is only in git history; fix: say so.
24. epics.md:107: calls deferred-work's supported-impact entry stale and open, though it is marked resolved; fix: delete the sentence or say the entry records it resolved.
25. ENGINE-SIGNAL-NODES planning inputs: B8/OO1 says CAT-003:81 and EL-208:100 time discharge from the tick after the rupture (both say the next substep), PP3 cites EL-208:73 instead of :150 and :153, VG-2 and BH-3 say the story names items its *Deletes* now names, and the "drive ledger bullet" link targets the story heading; fix: correct the descriptions and citations and anchor the link.
26. ENGINE-JOINT-KINDS' NoResponse case: its failure moves the load about g·h² = 9.81 ÷ 480² = 43 µm, inside its 0.5 mm bound; fix: assert the holding row's presence through the solver diagnostics read, or the load's speed at the substep's end (failure about g·h = 20 mm/s).
27. Attachment-limit case: owned by "whichever of ENGINE-FRACTURE and ENGINE-ASSEMBLY-JOINTS lands second", neither of which carries it; fix: put it in ENGINE-FRACTURE's acceptance on the prototype gate's minimal `AssemblyJoint` fixture.
28. Loop protocol :46 and role cards :95: the Early level proof sentence keeps a merge path for parallel publishers that one-slice-at-a-time excludes; fix: delete the merge clause in both.
29. delivery-workflow stage table (Integration, ElementProof, Element): "existing CAT engine migrations proceed before it" can read as running existing-CAT slices ahead of the programme; fix: say they run inside the engine programme's stories, or drop the exemption.
30. EL-241:71 to :78: the debit row has two owners while the Counts line says each missing row has one; fix: split it into debit and sharing rows, or drop the one-owner claim and name SUPPLY-DEMAND in the conformance bullet.
31. EL-242 section 7: the planned Acceptance is still todo-199, the shared scope index its own-anchor binding replaces; fix: element-242 co-anchored with sequence-task-800.
32. CAT-003:39, EL-101:70 and EL-090:128: "today's ENGINE-CONTACT-OBSERVATIONS text" where EL-090:42 names the hard-wired observer-to-outlet path; fix: apply EL-090:42's wording and the signal-nodes planning-inputs link.
33. CAT-042 (:37, open question 4, :269) and CAT-051 decision 5: the debit's move to ROW-KERNEL is credited to an unrecorded 8 December ruling, and CAT-042:269's "it also closes" has two antecedents; fix: cite the epics ownership lines and name ENGINE-SUPPLY-DEMAND as the closer.
34. EL-223 §5: the Files list omits the `VisibleSolidColliderTests.cs` Specs row, and the stale banner covers the rewritten coverage binding; fix: add the row and exempt the coverage-binding sentences.
35. epics.md wording: item 3 lists only some Epic 14 prerequisites, ROW-KERNEL's `ColliderShapeKind` names one of two enums, and SPATIAL-QUERIES orders single-collider results by pair order; fix: "waits for the stories its *Depends on* lines name", `PhysicsDeclarationValues.ColliderShapeKind`, canonical pair order for pair results only.
36. Citations: Multi-Domain :57's Δt is h; Constraints :92's "held case's 82 against 80" is the sleep case; delivery-workflow's D records cite 24y for the PlaytestDiagnostics Debug gate build, which the pre-commit hook and the local test authority state; Physics Core §5.6 item 2 calls the pair's larger rolling resistance a ROW-KERNEL law, though today's solver applies it (`WorkshopConstraintSolver.cs:231`); fix: each citation corrected.
37. `spec-s7-coverage-named-identity-admission.md:134`: "(A5, A7, main's anchor refusals)" cites the deleted row A5; fix: "(A7, main's anchor refusals)" or EL-223's coverage reader.
38. epics.md :84 (item 6) and :5651: restate the order without the LEGACY-0 gate and bound Early level proofs "before closure"; fix: link roadmap steps 4 and 5 (`#legacy-0-gate`, `#campaign-slices`, `#campaign-gate`, `#browser-phase`) and bound them "before the LEGACY-0 gate".
39. Fixed optical limits: [Multi-Domain §5](../../docs/design/multi-domain-simulation.md#5-optical-ray-propagation-engine-optical) (`multi-domain-simulation.md:73`) bounds every emitter to a fixed depth of 16 interactions, 128 segments, 0.001 W and 1e-4 m, against ENGINE-OPTICAL's declared per-emitter segment and interaction limits (`epics.md:5394`) and invariant 10, no fixed capacities (`architecture-and-isolation.md:101`); fix: restate §5's limits as declared per-emitter data and delete the fixed values; owner: this slice; escalation: the coordinator.
40. MNA stated as canonical: `docs/design/README.md:64` and [Multi-Domain §2](../../docs/design/multi-domain-simulation.md#2-electrical-supply-subsystem) (`multi-domain-simulation.md:34`, `:36`) make Modified Nodal Analysis part of the one supply mechanism, though no current engine story owns MNA, every spec's electrical ratings are read by nothing (for example `EL-086-obstacle-reversing-walker.md:55`), and Epic 9A's documentation story required the docs to say none exists until an element first needs it (`epics.md:2842` to `:2845`, historical); fix: state the supply graph as reachability over compiled supply routes and finite stores, and delete MNA from both; owner: this slice; escalation: the coordinator.
41. Linear gas path law: [Multi-Domain §4](../../docs/design/multi-domain-simulation.md#4-conserved-fluid-gas-airflow--granular-subsystem) (`multi-domain-simulation.md:60`) moves gas by q = conductance·max(ΔP, 0), against ENGINE-GAS-NETWORK's one throat law, choked or subsonic by the pressure ratio (`epics.md:4933`); fix: state the one throat law in §4 and delete the linear law; owner: this slice; escalation: the coordinator.
42. Offset centre-of-mass pose defect: `EL-193-domino.md:57` records that the worker writes the body origin into the lanes the host reads as the centre of mass, so the two agree only while the offset is zero, a pose-wire defect of every offset body owned by the element story [CAT-023c](../planning-artifacts/epics.md#cat-023c-domino-offset-centre-of-mass-and-presentation-origin) against engine first (REQ-12); fix: move the defect's correction and its case into an engine story's acceptance and repoint EL-193 and CAT-023c to it; owner: this slice; escalation: the coordinator, who chooses the engine story.
43. Story 15.0 narrower than its consumers: [Difficulty & Assistance](../../docs/design/difficulty-and-assistance.md) (`difficulty-and-assistance.md:21` to `:22`) states placement blending for any movable static part, but [Story 15.0](../planning-artifacts/epics.md#story-150-physical-placement-nudging--difficulty-assistance) (`epics.md:5675`) owns only the CAT-049 and CAT-050 criteria, a gap `CAT-015-bumper.md:76`, `CAT-048-pipe.md:84`, `CAT-054-ramp.md:43` and `EL-190-ramp.md:51` record; fix: widen the story's scope line to cover CAT-015, CAT-048, CAT-054 and EL-190 with CAT-049 and CAT-050, no design change; owner: this slice; escalation: the coordinator.
44. Large-island story (owner decision [24af](../../docs/planning/elements/readiness/owner-decisions-2026-11-22.md), 11 December 2026): the exact island kernel takes seconds per tick on one island of about 250 loose bodies (ENGINE-ROW-KERNEL's R2 pile, run log E23–E25) and a large island's exact solve can certify a wrong face, which the energy certificate stop contains but whose root cause is unknown (E24, E25; the six-body fixture `r2-tick414-step3-certificate.view` reproduces it); fix: write an engine story that owns the large-island cost (incremental factor updates across the active-set loop, the wrong-face root cause found against a double-precision check on that fixture) with R2's settled phase as its measurement, and place it in the engine programme; owner: this slice; escalation: the coordinator.

<a id="parallel-work-rule-owner-question"></a>
### Owner question: parallel work against Early level proofs (19 December 2026)

- source: `docs-planning-graph-consistency` item 28 and its review round 1 (finding F11); recorded by coordinator decision, 19 December 2026, under owner delegation.
- summary: AGENTS.md :28 limits parallel work to read-only drafting of the next spec (the pre-programme lanes of owner decision 24m were retired by 24z, 8 December 2026), while AGENTS.md :51 lets an Early level proof be authored and proven in its own worktree, with publication serialised one publisher at a time. The loop protocol's Early level proof rule (`_bmad/custom/bmad-loop-protocol.md:46`) and the role cards' Early level proof bullet (`_bmad/custom/role-cards.md`) add a merge path for the later publisher ("merges main once and repeats the full local round on the merged candidate"), which one slice at a time excludes. Whether Early level proofs may run in their own worktrees beside other work, and whether the merge clause stays, is for the owner to decide.
- evidence: AGENTS.md:28 and :51; `_bmad/custom/bmad-loop-protocol.md:46`; [owner decisions 24m and 24z](../../docs/planning/elements/readiness/owner-decisions-2026-11-22.md).
- owner: the owner answers; the coordinator raises the question. No slice edits AGENTS.md, the loop protocol or the role cards on this point until it is answered.
- status: open.

### Box–plane candidate list allocation (S6f shape-pair tables, 20 December 2026)

- source: S6f (`s6f-shape-pair-tables`) F4 per-cell measurement on fd8bd173, run log E11 (`f4-baseline.log`).
- summary: `WorkshopCollisionKernels.CollideBoxPlane` allocates its own `List<ContactPoint>(8)` candidate list on every call, contact or not (120 B per call); the other 14 no-contact solid cells and the pair-table lookup allocate nothing (F4). S6f moves only the selection of the function and leaves the kernel unchanged (contract Never: contact formulas keep their arithmetic). Reusing a per-engine scratch list is a kernel change with its own proof.
- evidence: `.tools/s6f-evidence/f4-baseline.log` (S6f worktree); `ShapeRouteTests.TheShapePairDispatchAllocatesNothing` names the excluded pair.
- destination: `ENGINE-TICK-ALLOCATION` (coordinator ruling, 20 December 2026, under owner delegation).
- owner: the engine queue.
- status: open.

<a id="static-frame-per-surface-material"></a>
### Engine backlog `static-frame-per-surface-material` (coordinator, 20 December 2026)

- source: EL-223's review round 1 STOP and the coordinator's ruling of 20 December 2026 under owner delegation ([contract](spec-el-223-passive-impact-scoop.md), Review Triage Log; [run log](run-logs/spec-el-223-passive-impact-scoop.md), probes 1 to 5).
- summary: a static frame carries one material. `SceneBodyGeometry` gives each scene body one `MaterialProperties`, and entry zero owns the whole base body, so every static collider of a part shares one restitution, friction and rolling resistance. EL-223's guide and perch want different surfaces: at frame friction 0.3 the guide kept more crest speed (the centred ball crossed its top at about 2.3 m/s, against 1.3 at friction 0), but the perch rolled a perched ball's leftover spin back off the rails onto the swing; at friction 0 the perch holds, and a ball 0.05 m off centre rocks on the guide and fails to crest it.
- gameplay reading: a grippier guide with a slick perch would widen the scoop's alignment tolerance beyond ±0.03 m, so a player's run-up need not be as exact.
- conversion condition: the first element whose play needs two materials on one static body, or an owner request to widen EL-223's alignment tolerance. That slice states per-collider materials in the scene schema and the contact pair rules, engine first (REQ-12), with no element-specific path.
- owner: the engine queue. Status: queued.

### S6e supply-route tick cost, recorded not gated (second review F1, 20 December 2026)

- source_spec: `_bmad-output/implementation-artifacts/spec-s6e-supply-control-port-route-tables.md` (AC4); one line: the reference supply scene's tick rose 2.6 % (3,400.4 against 3,313.7 ns/tick, paired, 4,080 B/tick both sides, timed on `2ff130f2`; the review fixes in `c537672f` were not re-timed; run log E7); destination `ENGINE-TICK-ALLOCATION` or the named performance gate; status: open.

<a id="sensor-volumes-e2e-residences"></a>
### Browser wire mock lacks the residence read (ENGINE-SENSOR-VOLUMES ruling 6, 20 December 2026)

- source_spec: `_bmad-output/implementation-artifacts/spec-engine-sensor-volumes.md` (D8, Spec Change Log 7.6)
  summary: `tools/e2e/workshop-wire.ts` builds a `WorkshopResponse` without the `residences` field that D8 appends after `physical_commit`. The file still compiles under the normal build; the browser suites that use it are deferred.
  evidence: G1 commit `f35fc2b3` (run log E9, E10); the conformance harness `tools/runtime/wire-conformance.ts` already repacks the field.
  destination: the post-catalogue E2E phase, which adds the field when it re-enables the browser suites; status: open.

<a id="sensor-volumes-e2e-passage"></a>
### Ball Detector browser cases re-run after the passage rewrite (ENGINE-SENSOR-VOLUMES E11 ruling 6, 20 December 2026)

- source_spec: `_bmad-output/implementation-artifacts/spec-engine-sensor-volumes.md` (G2; D12–D14, V8–V10, V14)
  summary: G2 changed the passage behaviour the Ball Detector shows in the browser: the aperture is frame-local at its placed, turned pose; a pair arms only on an approach from upstream of its rearm band (a lateral entry inside the band never counts); a declared minimum crossing speed gates the count (the Ball Detector's is 0); and the approach box grows by its frame's rotation. `tools/e2e/cat-002.test.ts` (placement and forward passage, reverse-passage control, Reset and save/load) was written against the deleted host tracker.
  evidence: G2 commit `fa1e94ea` and its E11 repair (run log E10, E11); native coverage in `BallDetectorTests`, `DeclaredIndicatorPassageTests` and `SensorVolumeTests`.
  destination: the post-catalogue E2E phase re-runs every `cat-002.test.ts` case against the current engine; status: open.

### Shape-pair dispatch allocation flake (ENGINE-ISLANDS-SLEEP informed re-review, Low, 20 December 2026)

- source_spec: `_bmad-output/implementation-artifacts/spec-engine-islands-sleep.md` (run log E9 and E10).
- summary: `ShapeRouteTests.TheShapePairDispatchAllocatesNothing` failed once in a full local round on `fb4c9ca7` (expected 0 bytes, measured 24,624), then passed three isolated reruns and the full rerun on the same HEAD. The test already measures `GC.GetAllocatedBytesForCurrentThread()`, so the 24,624 bytes come from the test thread itself and the cause is unknown. JIT tiering or on-stack replacement, or a lazy initialisation inside the measured loop, are candidates.
- evidence: logs in `.tools/engine-islands-sleep-evidence/repair/round2-flake/` of worktree `lane-tqc-b`.
- justification: pre-existing; no link to the ENGINE-ISLANDS-SLEEP diff, which changes neither the test nor `ShapeRoutes`; the clean full rerun on the same HEAD meets the full-round authority.
- owner: ENGINE-SENSOR-VOLUMES, assigned 20 December 2026 by the coordinator. The fix lands before that story's full round. Status: mitigated 21 December 2026 in ENGINE-SENSOR-VOLUMES G3 (run log E12); the cause is not proven. The original failure did not reproduce (0 of 40 isolated runs under full-suite load). A candidate mechanism was demonstrated in a standalone probe: a background gen-2 collection overlapping a window charged allocation-free code up to 7,976 B in about 0.7 % of windows (below the original 24,624 B), and 0 of 8000 inside a no-GC region. Every zero-allocation guard now measures through `CuriousContraptions.tests/ThreadAllocations.cs`: a fully optimised measured method (so no on-stack replacement compiles in the window, an effect seen only after G3 moved a loop into a lambda) inside a no-GC region, assertions still exactly 0. Reopen if any guard fails again.
- Re-checked 21 December 2026 (ENGINE-SUPPLY-DEMAND run log E12) against the two post-collection rebuilds that story found: neither explains it. `ShapeRoutes` and the collision kernels never called `Enum.IsDefined`, and 24,624 B is not a size of the generic-virtual dispatch cache (24 B + n × 48 B gives no whole n). Status stays mitigated.

### Element-spec sentences outside ENGINE-SENSOR-VOLUMES' clauses (its review repair, 21 December 2026)

- source_spec: `_bmad-output/implementation-artifacts/spec-engine-sensor-volumes.md` (run log E13).
- summary: found while the repair corrected these files' sensor rows; not this story's clauses.
  - `CAT-062-spring.md:101` and `EL-164-alternating-ball-diverter.md:165` say island sleeping is not implemented; ENGINE-ISLANDS-SLEEP published it.
  - `CAT-001-ball.md:48` cites `GatherAirflowBranches`, which no source file defines. A ball receives airflow at its collider samples through `GatherReceiverSamples` (`CuriousContraptions.Simulation/WorkshopPhysicsEngine.Airflow.cs:179`, called from `CollectAirflowBranches` at `:144`); `RotaryAirflowBranch` is the rotary-capture path, not the ball's.
- owner: ENGINE-SENSOR-VOLUMES, by the coordinator's ruling F-d (21 December 2026, under owner delegation: sweep now, not later).
- Status: resolved 21 December 2026 (run log E15). CAT-062 and EL-164 now state the delivered sleep rule. CAT-001, CAT-014 and EL-188 cite `GatherReceiverSamples`. The sweep rewrote, in context, every sentence in the current element specs that said island sleeping is absent or named ENGINE-ISLANDS-SLEEP as an open blocker (202 files), keeping the wakes still owed by ENGINE-FIELD-FORCE, ENGINE-IGNITION-BLAST, ENGINE-STATE-DELTAS, ENGINE-FRACTURE, ENGINE-JOINT-KINDS and ENGINE-THERMAL. The dated records under `docs/planning/elements/readiness/` stay as written. Nothing is left open.

### One-time allocation on the first passage candidate check (ENGINE-SENSOR-VOLUMES review repair, 21 December 2026)

- source_spec: `_bmad-output/implementation-artifacts/spec-engine-sensor-volumes.md` (run log E13).
- summary: in `SensorVolumeTests.AQuietApertureTickAddsNoAllocation`, the first `PhysicsGpuAbi.ValidateCandidate` call after the class's earlier tests allocates 3,552 B and every later call 3,312 B, the same as the scene without the aperture. The extra 240 B remains with `DOTNET_TieredCompilation=0`, does not return for cloned world arrays, and is absent when the test runs alone, so it is paid once per process, not per tick or per world. The test measures the second call; the cause is not established.
- owner: ENGINE-TICK-ALLOCATION (the allocation story). Reopen if the extra grows or recurs per tick.
- Status: closed 21 December 2026 (ENGINE-SUPPLY-DEMAND run log E12). Cause established: `Enum.IsDefined`'s member table, held weakly by the enum type's runtime cache, was rebuilt after a full collection; 240 B is one rebuild (RuntimeTypeCache 168 + EnumInfo 40 + values array 32). Fixed by `ClosedSet.IsDefined` in `2a7278ac`: in the unchanged class run the first check now equals every later one (3,360 = 3,360 B). The test's comment states the cause (`d5884c76`).

### Supply solve's logic read array, recorded not gated (ENGINE-CAPABILITY-INSTANCES B1 review repair, 21 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-engine-capability-instances.md` (B1; run log E18; blind review F4, informed review F6).
- **summary:** B1's repair made the steady supply solve allocate nothing per logic input and nothing per gate for its evaluation.
  - **How.** `CompiledSupplyGraph.Resolve` evaluates on stack scratch bounded by the 256-input maximum, and reuses each gate's last immutable powered words while they are unchanged.
  - **What a solve still allocates.** Two per-produced-read residuals remain:
    - one `ElectricalLogicRead[]` per solve that has gates (`logic.ToArray()`, the shape before B1 too);
    - one new powered-words array for a gate whose powered set changed on that tick.
  - **Test.** `SupplyLogicNodeTests.ASteadySupplySolveAllocatesNothingPerLogicInput` asserts that a 40-input gate allocates what a 2-input gate does, and the 2-input gate what a Junction graph does plus exactly one one-row read array.
  - **Not new.** The solve's other per-tick arrays (drive sources, outputs, commands) predate B1.
- **destination:** `ENGINE-TICK-ALLOCATION` (coordinator ruling, 21 December 2026, under owner delegation; the S6e AC4 precedent).
- **status:** open.

### What a quiet tick allocates (ENGINE-ROWS-IN-PLACE check C1, 26 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-engine-rows-in-place.md` (C1 and its run log).
- **summary:** `WorkshopPhysicsEngine.Advance` allocates 2,024 B in every tick of a scene with one sphere moving, one asleep and no contact (`PostCollectionAllocationTests`), before and after that slice.
  - 1,280 B: four `PhysicsWorldLayout` objects of 320 B, one of them made by `Advance` itself.
  - 400 B: ten boxed enumerators of 40 B over lists of `SimBody` and `SimCollider` read through an interface; two of them in every substep.
  - 224 B: the four dictionary builders for captures, works, integrity and touches.
  - 64 B: a `HashSet<PrismaticConstraintId>`. 56 B: the tick's `PhysicsInteractionSnapshot`.
- **evidence:** types and object sizes from the runtime's allocation sampling over 40,000 repeats of one tick (749 samples), the total and the 80 B of each substep from the thread's byte counter. The count of ten enumerators is what remains of the total, not a count.
- **destination:** `ENGINE-TICK-ALLOCATION`.
- **status:** open.

### Schema enums with no 0 member need explicit field defaults (ENGINE-CAPABILITY-INSTANCES B2a review note, 22 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-engine-capability-instances.md` (B2a; run log E23; contract R6).
- **summary:** Some schema enums in `schemas/workshop_wire.fbs` have no member with value 0, for example `WorkshopRuntimeRole { Browser = 1, Simulation = 2, Animation = 3 }`. While wire fields stay raw integers this is harmless. When a field is typed as such an enum, flatc needs an explicit default that names a declared member.
- **destination:** `ENGINE-WIRE-ABI` (W4, typing the raw fields).
- **status:** open.

### Fan supply labels derived from its enum (ENGINE-CAPABILITY-INSTANCES B2a hardening note, 22 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-engine-capability-instances.md` (B2a; run log E26; blind review F3, ruled not a finding by the coordinator under owner delegation).
- **summary:** `FanElementDeclaration.SupplyMode` is a `private` element enum whose value is carried only as the option index of the Fan's own `supply` choice parameter (`Select`, `(int)mode` into a `ChoicePredicate`). The choice labels `["Self-contained", "Electrical", "Shaft"]` are written separately from the enum, so their order and the enum's order are coupled by position.
  - **Already guarded:** `PackageRuntimeParityTests.cs:669` pins the labels, and `FanIntegrationTests.cs:504` and `FanAdmissionTests.cs:208` drive each index to its behaviour.
  - **Hardening:** derive the choice labels from the enum, so one declaration owns both the order and the names.
- **destination:** the Fan element's next change, or a declarative-choice slice that derives labels from closed sets. No Fan code changed in B2a.
- **status:** done, 31 December 2026 (PLAY-KEEP, small words): the Fan's options are read from its enum, and are called "Its own power", "Power" and "Belt".

### Latent enum-conversion forms the B2a guard does not decide (ENGINE-CAPABILITY-INSTANCES B2a owner deferral, 22 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-engine-capability-instances.md` (B2a; run log E29; blind review of dad1b400, F1 to F3).
- **summary:** B2a's semantic guard (`WireEnumMirrorTests.EveryEnumConversionIsOfASetWhoseRoleLetsItConvertThere`) decides representation conversions and value-list position uses (run logs E26 to E28). It does not decide these library forms, which can turn a closed set into a number or text, or back:
  - `Enum.Parse` or `Enum.TryParse` on numeric text;
  - a `D` or `X` format: `$"{p:D}"`, `string.Format`, `IFormattable.ToString`;
  - `Type.GetEnum*` reflection;
  - the `Enum.GetNames` list read by position;
  - struct pointers holding a set, `Marshal` and `Buffer.MemoryCopy`.
- **Live instances:** none in the guard's production scope on ffc510a8.
  - B2a replaced the only by-name parse sites, `BundleSchema.cs` and `AuthoredInstanceTemplate.cs`, with `ClosedSet.TryParseName`.
  - Census: `.tools/g2b/round9-deferred-forms-census.log`.
  - Outside that scope, no tool reads an enum with `Enum.Parse` or `Enum.TryParse` any more; the lint rule `no-raw-enum-parse` refuses both.
- **Rationale:** owner decision, 22 December 2026 (AskUserQuestion, "Defer to WIRE-ABI"): latent guard gaps with no live production instance are deferred to ENGINE-WIRE-ABI, because the generated typed fields in W4 enforce schema enums structurally. A record field typed as its schema enum cannot carry a set that a hand-written conversion produced. B2a's round-8 allow-list attempt is recorded in run log E29, with its census of 460 lines in `.tools/g2b/round8-census.txt`. It showed that a syntactic allow-list over C# library generics does not converge.
- **destination:** `ENGINE-WIRE-ABI` (W4, typing the raw fields). Until then, a hand-written by-name or order table encoding a set into or out of a record is a review-time D2 check (contract D2).
- **status:** open.

### Element-card content corrections found by the C1 citation sweep (ENGINE-CAPABILITY-INSTANCES C1 records, 24 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-engine-capability-instances.md` (C1; run log E39, "Open for the coordinator", and E41).
- **summary:** C1's citation sweep repaired line numbers only. These claims are wrong in content, not in their line numbers, and C1 did not cause them. Line references are at f8c3e975.
  - **Measured as older than C1.** Each claim's subject reads the same at 882833cc and ddc2b3b1:
    - `EL-099:117` still says the centre-in-volume rule is not declared. `ResidenceOccupancy.CentreInVolume` existed before C1, and ENGINE-SENSOR-VOLUMES is done.
    - `RAD-14:23` names an electrical node the Powered gate no longer has.
    - `RAD-20:109` and `TH-30:98` name a Fan consumer rating of 480 W that no longer exists.
    - `TH-02:24` and `TH-13:24` name a Receiver `Colliders` list that no longer exists.
  - **Older than C1 by the sweep subagents' reading, not measured:**
    - `EL-067:41` cites a contact-regularisation site that no longer exists.
    - `EL-192:139` says residence scans every dynamic body; it uses spatial queries in `WorkshopPhysicsEngine.Sensors.cs`.
    - The performance-gap rows in CAT-015, CAT-052 and CAT-063 name row-scan loops that are gone.
    - EL-070 to EL-074 call the parity test's `materials.Single` line a "placement switch".
    - `WorkshopPhysicsEngine.cs` citations past the end of the file in CAT-023, CAT-063 and CAT-065, and `CAT-002:49`.
    - Obsolete premises in the readiness summaries batch-a, batch-b, batch-c, batch-e, batch-k and batch-o, in `spec-engine-goal-evaluation` lines 87, 154 and 230, in `spec-family-ball-presets` lines 140 and 141, and in `spec-9r-10` line 117.
    - Drift in files C1 did not change, for example `EL-062:51`'s `MechanicalContractValues.cs:89`/`:104`, `EL-157:64` and `EL-123:99`.
  - **Found by C3's reviews, older than C3** (citations that miss their subject at 327abf11; C3 did not edit these lines):
    - EL-082, EL-083, EL-084, EL-086, EL-087 and EL-088 cite `BundleValidator.cs:616`–`:619`.
    - EL-077, EL-084, EL-098 and EL-191 cite the Wall's material at `WallElementDeclaration.cs:51`; it is at `:47`.
    - EL-118, EL-119, EL-190 and GAP-04 cite the Ramp's material at `RampElementDeclaration.cs:56`; it is at `:52`.
    - CAT-048, EL-060, EL-069, EL-070, EL-071, EL-072 and EL-242 cite `MaterialProperties` at `ColliderDescriptor.cs:21`; it is at `:23`.
    - `EL-099:60` and `:116`, `EL-114:68`, `EL-117:65`, `EL-193:54` and `CAT-058:175`.
    - `delivery-batches.md:379`.
    - `EL-241:24` cites `PoweredGateElementDeclaration.cs:94`, past the end of the file, for a 20 W rating the declaration does not state.
    - `epics.md:4785` cites `SceneGeometryExtractor.cs:103` for a defect list whose subject has gone.
  - **Found when C3 merged main `e1de3ceb`, older than both slices** (citations into files ENGINE-SUPPLY-SHAFT-SOURCE moved, which already missed their subject at 9014464e and are left as they were):
    - `WorkshopPhysicsCompiler.cs`: CAT-023:56, CAT-063:98, EL-066:113, EL-068:110, EL-082:88 and :108, EL-083:76 and :94, EL-084:75, EL-086:90 and :111, EL-087:84 and :105, EL-109:40, EL-111:97, EL-117:66, EL-167:25, EL-168:25, EL-170:76, EL-171:25, EL-215:73 and `vertical-delivery.md:189`.
    - `SupplyBundleValidation.cs`: EL-018:43, EL-030:90, EL-167:38, :78, :79 and :145, RAD-09:35 and :64, RAD-15:69, :70 and :72, and TH-30:43.
    - `WorkshopPhysicsEngine.cs`: EL-067:41, EL-192:68 and :139, RAD-22:70 and `architecture.md:95`.
    - The story records in `epics.md` cite many moved lines; they are planning inputs, re-read when their story is planned.
  - **Dated records stay as written.** The readiness batch summaries declare themselves dated, so their text is not rewritten (run log E40). A current pointer goes only into a record's existing "Current pointers" note, if it has one.
- **rationale:** new work queued by the coordinator on 24 December 2026, under owner delegation. It is not a deferred review finding, and C1 does not own it.
- **destination:** a docs cleanup slice that corrects each claim against current code.
- **status:** open.

### A dead Animation worker tells the player nothing (lesson-goal-hotfix, 24 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-lesson-goal-hotfix.md` (sections 1 and 2; blind review note).
- **summary:** when the qualified Animation worker refuses a control or fails, `failAnimation` (`CuriousContraptions.web/wwwroot/workshop-client.ts`) terminates it, and the only report is a presentation-fault diagnostic. The session runs on. From then on every declared animation stands still, and "SOLVED!" can never appear, because its opacity comes from that worker. A solved lesson then looks unsolved.
- **evidence:** this is how the shipped game behaved before f0cac51b: every lesson lost its goal message and part animation at the moment of solving, and nothing on screen said so.
- **rationale:** the hotfix removed the known cause of the failure. What the player should be told, and whether the goal message should depend on a cosmetic worker, is a design decision.
- **destination:** the next Animation worker lifecycle slice.
- **status:** open.

### A control can reach the Animation worker before the installation it names (lesson-goal-hotfix, 24 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-lesson-goal-hotfix.md` (section 2).
- **summary:** `ReceiveAnimationControl` (`CuriousContraptions.Animation.Worker/Program.cs`) throws "Foreign channel control." for a control whose cadence or world is newer than the installed schedule, and that retires the worker. The main thread learns of a new installation by the Simulation worker's `postMessage`; the Animation worker learns of it by its own `MessagePort`. The browser does not order two channels, so a control sent at once after a commit may arrive first.
- **evidence:** found by reading. It has not been seen in Chrome. The native test client delivers both in step, so no native test can show it.
- **rationale:** ordering across the channels is a protocol change, outside the hotfix.
- **destination:** the next Animation worker lifecycle slice, with the entry above.
- **status:** RESOLVED by `PLAY-KEEP` (31 December 2026; [contract](spec-play-clear.md#play-keep), "Settled while building"). It was seen in Chrome when the page began to open a kept machine: 12 of 33 reloads hung. The worker now holds a request for a later installation until that one comes. Tests: `WorkerHostStartupTests.AControlThatComesBeforeItsInstallationIsAnsweredAfterIt` and `AControlWhoseInstallationIsTakenBackIsRefusedAndTheNextIsTaken`.

### A wider clock exchange for slow computers (live-load-repair blind review C2, 24 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-live-load-repair.md` (C2; run log E5).
- **summary:** a device that never completed an exchange within 31.6 µs never started.
- **status:** RESOLVED by `812706fc`: the width of an exchange is measured and carried, up to 2 ms (contract L15 to L17, run log E8).

### Defect: a device that needs 2 ms or more for every clock answer never starts (live-load-repair, 24 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-live-load-repair.md` (L15, L17; run log E8).
- **summary:** it breaks the owner's rule "We shouldn't stop the game due to slowness". An exchange counts only when it ends within 2 ms, because the Simulation worker stands still while it asks. If none does, the start waits without end. After three seconds the page says that it matches the clocks and that reloading does not help.
- **evidence:** Chrome with a clock worker that is 2 to 5 ms late at every answer: not usable after 90 s. If it is that late only after it has slept, as a phone is, the game starts in 5 s. All 500 exchanges on the owner's phone ended within 2 ms.
- **destination:** ENGINE-ONE-TICK, which leaves no clock exchange at all. Accepted for `812706fc` only (coordinator, 24 December 2026).
- **status:** done with ENGINE-ONE-TICK (25 December 2026): there is no clock exchange, so no start waits for one.

### Defect: on a slow page a run plays but its picture stands still (live-load-repair, 24 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-live-load-repair.md` (run log E8, with the script and its commands).
- **summary:** the run timer counts while the parts hang where they were placed. The clock repair did not cause it: `85929552` does the same.
- **evidence:** Chrome with the page's processor slowed twenty times: no drawn time passed in 6 of 6 runs (4 of `812706fc`, 2 of `85929552`). Slowed six times, the picture halts for 0.5 to 1.3 s with `812706fc` and for 0.6 to 5.5 s with `85929552`.
- **cause:** probable, not proven. `WorkshopPoseHistory` keeps seven poses, 58 ms at 120 Hz. A page that handles them later than that finds no two poses around the time it wants to draw.
- **destination:** the slow-run work and ENGINE-ONE-TICK. Owner: agent `a0172c2be9bc94caf`.
- **status:** the named cause is gone with ENGINE-ONE-TICK (`d3211df5`): there is no history of seven poses any more. Slowed 4 times with 133 parts the page shows 46 to 50 new pictures a second. Open: slowed 6 and 20 times, as in the evidence, was not measured again.

### Browsers whose clock moves in steps of 20 µs (live-load-repair, 24 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-live-load-repair.md` (L15).
- **summary:** Firefox and Safari have not been tried. A clock with 20 µs steps does not fit the declared 100 µs timestamp uncertainty, so that number itself must grow, and it is fixed in several places.
- **destination:** the browser checks of the release, for trying both browsers.
- **status:** the clock part is done with ENGINE-ONE-TICK (25 December 2026): no timestamp crosses a worker, so there is no uncertainty to declare. Open: Firefox and Safari have still not been tried.

### A Bumper put down slightly overlapping the ball stops the Run (lesson-goal-hotfix, 24 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-lesson-goal-hotfix.md` (section 7).
- **summary:** the bench accepts a Bumper that slightly overlaps a ball. On Run the simulation stops and the player reads "The GPU simulation stopped: InvalidRead. Reset to retry.". Natively the refusal is "Contact speed exceeds its admitted domain." from `ContactSpeed.Validate` (`ContactWorkDeclarationValues.cs`).
- **evidence:** "A little sidekick", ball at (-3, 4): Bumper at (-3.4, 3.1) in Chrome, stopped at 0.25 s; the same place and (-3.3, 3.1), and x -3.5 to -3.3 at y 3.2, natively. It also happens with the ball at y 3 and 3.4, so it does not come from the lesson's new layout.
- **cause:** the reported speed was not too high but negative. A ball that touches two solids of one part at once was reported at the contact with the most load, also where the ball was leaving that solid, instead of the one it arrived at. No energy came in.
- **destination:** none left.
- **status:** done (contact-hit-report, 25 December 2026): a hit names the most loaded contact among those that arrived at the admission speed or faster (`ContactWorkHitReportTests`). Bumpers put down over the ball at x -3.5 to -3.0 and y 3.05 to 3.45 either run or are refused in words before the Run.

### PLACEMENT-ASSISTANCE: parts do not glide into place at Run (lesson-goal-hotfix, 24 December 2026)

- **source_spec:** `docs/design/difficulty-and-assistance.md` section 2 and `docs/design/visual-and-ux-design.md` section 6 (Difficulty Assistance Blend).
- **summary:** the design says that a movable static part put down near its place glides there at Run. Every lesson carries the data for it (`position_window`, `rotation_window`, `max_position_correction`, `max_rotation_correction`, `blend`), but no simulation code reads it. Only the Receiver's guidance uses the profile.
- **evidence:** `engine/PartAssistance.cs` held the quintic blend from ca84a4cb (27 September 2026). cf46eb99, "purge verified non-pipe legacy implementation" (10 October 2026), deleted it without a replacement. Today only templates, codecs, saves and tests name the fields.
- **rationale:** a feature of its own, not part of the opening view; the lessons must forgive a miss without it.
- **destination:** its own story, owner this lane, after the Bumper repair. It also lists other features that cf46eb99 removed and the design still describes.
- **status:** open.

### BENCH-EDGE: a ball rolls on in the air beyond the bench (lesson-goal-hotfix, 24 December 2026)

- **source_spec:** `docs/design/visual-and-ux-design.md`, Workbench: a solid tabletop of 16.8 x 0.06 x 9.8 m.
- **summary:** a ball that rolls off the bench goes on at bench height over an unseen floor. The solid must end where the drawn bench ends, and the ball must fall. What becomes of a body that falls for ever needs a defined answer; the design is to be searched for one first.
- **evidence:** live playtest: a Basketball that rolls off the front slows and stops in mid-air after about 16 s.
- **rationale:** a change of the shared physics scene, outside the opening view.
- **destination:** its own story, owner this lane, after the second page commit.
- **status:** done with BENCH-EDGE (`spec-bench-edge.md`, 30 December 2026): the bench is solid where it is drawn (`WorkbenchSolids`), what falls comes to rest at the edge of the world (`PositionEdge`), and the page says so.

### HOLLOW-PAIR-COST: one exact test of two pipe walls that nearly touch holds a frame (lesson-goal-hotfix, 25 December 2026)

- **source_spec:** `spec-lesson-goal-hotfix.md` section 9, "One search in portions"; the frame limit there is 100 ms.
- **summary:** a Pipe in hand that comes near another pipe's end needs one exact overlap test of two hollow shapes. The placement search can pause only between such tests. The query itself has to become cheaper.
- **evidence:** Chrome, release build, 36 parts, on a Mac only: one frame in about 300 with a Pipe in hand took 100 to 167 ms, all others at most 33 ms. A click over a full bench, its search spread over frames, holds the page for at most 200 ms, and 800 ms slowed 4 times. A part of a full bench dragged across it took frames of up to 100 ms (Pipe) and 133 ms (Funnel), the same as before that change, and 367 and 433 ms slowed 4 times, against 300 and 400 ms before. On the bumper-shape branch, 25 December 2026, with the search changed (spec section 9): no frame over 67 ms at normal speed in nine sweeps, and one of 283 ms slowed 4 times, a 90 degree bend put on a bend. An 8 m Pipe dragged beside a 6.9 m Wall or beside another 8 m Pipe, 101 and 140 ms natively in a Debug build, took frames of at most 33 to 67 ms in Chrome, and 100 to 183 ms slowed 4 times. On `c2dc6485`, 26 December 2026, load 7 to 19: a click held the page for at most 67 ms, and 267 ms slowed 4 times; the longest frame with a part in hand or dragged was 67 ms, and 117 ms slowed 4 times (the dragged Pipe), 17 ms with the bend put on a bend. Natively that test takes about 1.7 ms; that it is the cause of the long frame follows from native timing, not from a measurement in the page. No real phone was measured. A Weight 0.16 m through the breech of a level cannon keeps the Simulation worker 67 to 100 % busy for as long as it lies there (Chrome, loaded Mac).
- **rationale:** the query belongs to the shared physics engine, outside the opening view.
- **destination:** the engine performance stories.
- **status:** open; accepted by the coordinator for this slice.

### WASHED-OUT-TOPS: pale tops lose their colour in the bench light (bumper-shape, 25 December 2026)

- **summary:** washed-out tops are a matter of the whole scene (the bench too), not of one part. Owner: visual pass.
- **status:** open.

### KEEP-WORK: a reload loses the lesson and the machine (lesson-goal-hotfix, 24 December 2026)

- **source_spec:** `docs/design/scene-graph-and-compilation.md` section on construction-only `Save`. It defines when a save is admitted and what it holds. A search of `docs/design` and the requirements on 24 December 2026 found no rule for what a reload or a return visit opens.
- **summary:** after a reload the player finds an empty Free workshop: neither the lesson they were in nor the machine they were building. A saved machine returns only through Load.
- **evidence:** live playtest by the playtest lane.
- **rationale:** the design has no answer yet, so it needs a design decision first; the opening view does not depend on it.
- **destination:** its own story, for the coordinator to schedule. Its first step is that decision.
- **status:** open.

### A second window opened while a takeover is under way (live-load-repair blind review, Low, 24 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-live-load-repair.md` (L10).
- **summary:** the second window can be told to close windows or to reload, although neither is needed. One reload cures it.
- **destination:** the next change of the isolation worker. Owner: startup lane.
- **status:** open.

### Memory and download size of the live game (24 December 2026)

- **summary:** the game adds about 850 to 900 MB of memory in Chrome (one headless run; the page's own process held 643 MB). The engine's memory starts at 256 MB and each worker's at 32 MB. Every player downloads `_framework/dotnet.native.js.symbols`, 1.89 MB compressed and 19.44 MB unpacked, and the runtime keeps its text to name functions in error reports. Both workers already build without this file (`WasmEmitSymbolMap` is false); the web project does not set it.
- **destination:** a later performance slice; the coordinator chooses it.
- **status:** open.

### The loading screen counts unpacked bytes (24 December 2026)

- **summary:** "48 of 53 MB" counts the files as they are after unpacking. The player downloads much less and should read the real amount.
- **destination:** the next change of the loading screen; the coordinator chooses it.
- **status:** open.

### Reading the observation port ends the game (24 December 2026)

- **summary:** `freeze` (`CuriousContraptions.web/wwwroot/workshop-observation.ts:170`) freezes objects that .NET must still release, and the .NET runtime exits soon after a read ("Cannot assign to read only property 'Symbol(wasm cs_owned_js_handle)'"). No player code reads the port. `85929552` does the same.
- **destination:** before the post-catalogue browser phase, whose suites read the port.
- **status:** open.

<a id="belt-follows-the-preview"></a>
### While a connected part is dragged, its belt should follow the preview (drag clock hotfix, 24 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-drag-clock-hotfix.md` (known limits; run log E6).
- **summary:** a wish for play. While a player drags a Motor or a Conveyor, the part follows the pointer and its belt stays at the installed place until the drop is committed.
- **evidence:** the preview is the installed part's own node, moved by the pointer in `Workshop` (`ui/Workshop.cs`, `_selected.Position = ClampPlacement(...)`). The belt is drawn from `MachineWorld.MechanicalFrames`, whose geometry is computed from the committed physics state, so no preview position reaches it. Supply cables do follow, because they are drawn between the parts' nodes.
- **seen live, 1 January 2027:** the same with the Move arrow, for the Conveyor and for the Motor (mark 639343864352353873), and with the Resize squares of the Conveyor (mark 639343819778489958). The belt is right again on release or Escape. So it is older than [conveyor-dimensions](run-logs/conveyor-dimensions.md) and did not block it. Pictures, git-ignored in the playtest lane's worktree: `.tools/play/out/belt-9.png` (Move) and `.tools/play/out/belt-4.png` (Resize).
- **destination:** the belt-drawing slice, with [the treads, the arrow and the crossed look](#conveyor-treads-and-arrow) (coordinator, 1 January 2027).
- **status:** open.

### ENGINE-ONE-TICK: one master tick, one snapshot per tick, and a page that paces itself (play faults, 24 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-play-faults-1.md` (Fault 1d, open limit).
- **aim:** the owner asks for no separate clocks but one master tick clock, better buffering, and performance on highly complicated machines. The tick number is the only time that workers share, so no picture depends on a clock agreed between workers.
- **evidence:** the workers share lock-free rings, but also wall time, and that is the coupling that still causes timing faults. Bodies are drawn from the page's pose history, belts and declared parts from the worker's own pulse. After a pause a belt was up to 53 ms and a declared part up to 37 ms behind the bodies (numbers in the contract). A belt whose ends move then stands off its wheels for up to two frames.
- **the design text comes first:** `docs/design/worker-transport-and-lifecycle.md` sections 1, 5, 6 and 7, `architecture-and-isolation.md` and `animation-and-rendering.md`. The coordinator's design (24 December 2026):
  1. **Master tick.** Only Simulation decides when a tick happens, paced by its own local monotonic clock. A tick number and the run epoch are the only time that crosses a worker: no nanosecond stamps, mappings, probes or renewals between workers.
  2. **One snapshot per tick in the ring.** The pose ring's slot grows to everything that a frame needs of a tick: poses and velocities, connection state, declared channels' values, run clock, completion and lost time, and the range of the event ring up to that tick. One sequence-locked slot, written once, read whole. The ring keeps N slots, not two: with two the writer must wait or the reader tears. Its depth follows from the delay, the tick rate and the catch-up burst, as section 6 derives it.
  3. **The page paces itself.** It keeps a playhead in ticks, advanced by its own frame time and held a small delay behind the newest tick. A rate change of a few per cent, not a jump, corrects it towards that distance. It interpolates between two slots and holds the last one if none is newer; after a long gap it jumps once. The delay adapts to the measured irregularity of arriving ticks, within limits, so that a phone gets a longer one and a fast computer a short one.
  4. **Everything of a frame comes from that one read:** bodies, belts, ropes, lamps, gauges, clock.
  5. **Deletions, forward only:** `clock-master.ts`, `clock-ring.ts`, the derivation and mapping classes, their codecs and schema records, the start's clock qualification, the renewals and their tests. This also removes the start condition that shuts phones out. To be verified first: that only the page, the Animation worker and Simulation's schedule use them, that commands already use ticks, and that there is no sound yet. If a user is left, the start must not wait for it. Future sound takes ticks and the page's playhead.
  6. **Animation worker.** If only event pulses and easing remain after 4, the page evaluates them from tick numbers, and the worker goes with its .NET runtime. If the page's frame time on a slow device forbids that, the worker stays and reads the same slot. Decided by measuring.
  7. **Large machines.** Measured before and after, on the 34-part machine and on one of about 150 parts, in Chrome, at normal speed and with the processor slowed six times: tick time, page frame time, bytes copied per tick, start time, memory. The slot is written straight from the solver's columns, without composing and a second copy, if the threads build allows it today. Sleeping bodies are marked unchanged, so that the page skips them. No allocation per frame. The largest remaining cost is named for the performance stories.
- **first numbers of a large machine** (142 standing parts, native Release, optimised, loaded Mac, 24 December 2026): 4 to 6 ms a tick once the parts stand. Finding contacts takes 45 % of a tick, building the solver's rows 14 %, checking the finished tick 10 %, dropping contacts at inner edges 7.5 %, publishing 6 %, finding pairs 5 %. Two leads:
  1. Boxes against hollow shapes take 31 %, although nothing moves. Their contacts could be kept while neither body moves.
  2. Checking the finished tick takes 10 %.
- **the same machine in Chrome** (release bundle, loaded Mac, 25 December 2026): 55 % of real time, a frame each 22 ms, the longest gap between two frames 130 ms.
- **also to be accepted by it:**
  1. A device whose workers answer each other only after 2 ms or more starts and plays; until now it never started.
  2. A page slowed 6 and 20 times shows the ball moving in the frames that it draws, measured by the ball's height against the run clock. The play-faults slice repaired this for the present history of poses; the new ring must keep it, and remove the gap of about a second without a frame just after the start at 20 times.
- **tests:** irregular, late and burst arrivals; any clock offset or drift between the workers, which must make no difference at all; 10 to 100 % speed; screens of 30, 60 and 120 Hz.
- **owner and order:** the play-faults lane, its next slice, not before this slice's three open commits (pause rule, declared parts, box and ring) are in. The lane then first gives the coordinator its plan and what it would do differently.
- **status:** published as `d3211df5` on 26 December 2026 (`spec-engine-one-tick.md`).

### PAGE-MEMORY-GROWTH: the page's memory grows for as long as the game is open (ENGINE-ONE-TICK, 26 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-engine-one-tick.md`.
- **summary:** a page with 142 parts grows by 4 to 5 MB a minute and does not stop within 40 Runs. The published main does the same, so ENGINE-ONE-TICK neither brings nor worsens it.
- **evidence:** Chrome, compiled bundles, 142 standing parts, a Run of 25 s and a Reset of 5 s, 26 December 2026.
  - The page's process after Reset at Run 1, 20 and 40: main (`2715d877`) 1,164, 1,223 and 1,267 MB; `01a86358` 841, 936 and 1,006 MB. Over the second half that is 4.7 and 4.6 MB a minute.
  - **Not .NET:** after a forced full collection at Run 1, 5, 20 and 40 the live heap is 10.7, 10.2, 10.2 and 10.2 MB on the page, 5.3 MB in Simulation and 5.8 MB in Animation each time. It is as flat after 200 Runs of 3 s.
  - **Not the workers:** the used pages of their wasm memories stop by Run 10, at 48 of 66.5 MB (Simulation) and 44 of 66.5 MB (Animation).
  - **The page's wasm memory:** its used pages rise in Runs of 12 s with a Reset of 3 s, `3c6a35e3` 158, 164, 176, 196 and 219 MB at Run 1, 10, 30, 60 and 90, main 162, 168, 184, 209 and 237 MB at the same Runs. **It does not stop at the memory's size of 256 MB:** by Run 90 main's memory itself had grown to 307 MB. `3c6a35e3` still had 256 MB there; that its memory stops is not shown.
  - The page's JavaScript heap grows by about 0.07 MB a Run in both. The graphics buffers do not grow.
  - In Runs of 3 s the growth followed the time and not the number of Runs. That points to something done in each frame.
- **what it needs:** three pages of 20 minutes each, one that stands in Build, one in a Run without parts and one with 142 parts, and the used pages of the page's memory; then the engine's own memory counter beside them; then what each frame hands over between .NET and the engine (strings, arrays, callables, handles that are not freed).
- **cause (found on 26 December 2026):** Godot steps its own, unused physics 120 times a second, and its build without threads never frees the task groups that each step opens.
- **after the repair:** 0.5 MB a minute over Runs 21 to 40, flat within the scatter. A page without parts rises by 15 MB in 20 minutes and falls again: .NET garbage collected late, shown with a forced collection.
- **owner:** the ENGINE-ONE-TICK lane (agent `a02a9638971564291`), directly after its publication.
- **status:** published as `4d9950c7` on 26 December 2026 (`spec-page-memory-growth.md`). It was deferred by the coordinator under the re-review exception (owner decision, 21 November 2026): confirmed after the third review pass, outside the repair diff, as old as main.

### Screens above 165 Hz do not show quite even motion (ENGINE-ONE-TICK, 26 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-engine-one-tick.md`.
- **summary:** an observation, not a promise. The page draws 60 pictures a second. On screens faster than 165 Hz, frames that come unevenly still shift some pictures by one screen frame.
- **evidence:** the blind reviewer's model of the rule with frames up to 2 ms early or late: 22 % of the distances are wrong at 240 Hz (51 % before `3c6a35e3`) and 48 % at 360 Hz. From 60 to 165 Hz the tests cover it.
- **status:** open, without a date.

### HIDDEN-TAB-PAUSE: a tab that is hidden pauses its run (play faults, 24 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-play-faults-1.md` (Fault 1g).
- **summary:** `docs/design/worker-transport-and-lifecycle.md` section 5 says that hidden tabs pause by themselves. This is not built: a hidden run goes on, and a player who comes back finds it further on or over.
- **what it needs:**
  1. A new call from the page to C#, because the page's `visibilitychange` does not reach the Workshop today.
  2. A rule for a Run that is still starting when the tab is hidden: it has no phase that Pause accepts.
  3. A visible Resume in the bottom bar, with words, so that a player on a phone sees why the machine stands still and how it goes on.
- **destination:** its own slice, after the phone layout has landed.
- **status:** open.

### Part animation, hint and goal channels keep only their newest sample (drag clock hotfix, 24 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-drag-clock-hotfix.md` (known limits).
- **summary:** a sample that is ahead of the drawn frame can be replaced before its time is shown, as happened to the belt. That is safe while animation does not run faster than presentation, and no control in `ui/` changes these rates.
- **destination:** the slice that adds a control for either rate; it gives these channels the belt's queue.
- **status:** closed by play faults (Fault 1f, 24 December 2026). It was not safe at equal rates either: with the frames on the worker's pulses, or the page's clock behind, every sample was replaced before it was shown. Each channel now keeps its samples in order.

### A jet's two allocations can each allow a rounding step (ENGINE-SIGNAL-NODES blind review, 24 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-engine-signal-nodes.md` (Review Triage Log; run log E10).
- **summary:** a supply-fed jet passes the shared allocator twice: once for its share of the source, once to share its own limit between the samples it reaches. Each pass may allow one rounding step over its budget, so a jet with many samples could add enough of them for the committed read's budget check to stop the Run.
- **evidence:** no shipped part reaches it, because none has more than four airflow samples. The blind reviewer's probe of both passes with four samples is `AJetPastBothItsLimitsPassesTheRead`, in the review checkout only.
- **destination:** the first slice that adds a part with more than four airflow samples; it checks a jet on a fully loaded source.
- **status:** open.

### The page of a small phone on its side has no room for the menu (PLAY-TOOLS, 25 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-play-tools.md` (the page is laid out for desktop and laptop windows).
- **summary:** at 568 by 320 CSS pixels the list inside the Menu panel shows no whole button, so the row "Fine rotate" and the numbers below it are hard to reach. The panel stands between the top row (74 units) and Run (112 units above the lower edge), which leaves about 124 units with its margins.
- **evidence:** the row `568, 320` of `TheKeysLieInsideThePageAndOffTheNumber` found no whole button to swipe on and was removed with this entry. The rows 412 by 915, 915 by 412, 320 by 568 and 360 by 740 stay.
- **decision:** the user has set phones aside ("let's focus on desktop or laptop play only").
- **destination:** the phone layout, when phones are taken up again. It restores the row.
### Asking the observation port for the committed state ends the page's .NET runtime (play faults, 25 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-play-faults-1.md` (Fault 1g).
- **summary:** `freeze` in `CuriousContraptions.web/wwwroot/workshop-observation.ts` freezes the answer of each query with all that it holds, and with it the objects through which the page and .NET know each other. The runtime later cannot write its handle (`cs_owned_js_handle`) into one of them and exits, and the game stands still.
- **evidence:** seen once in Chrome on a release bundle, in a test script that called `query`; the same recipes without the call run clean. No player's action calls the port, only browser suites and scripts do.
- **what it needs:** freeze only the plain data of an answer, or copy it out first; and a test that a queried page still plays after a garbage collection.
- **destination:** the browser phase after the catalogue at the latest, because its suites use the port.
- **status:** open.

### A cannon does not say why a ball never fires (play faults, 25 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-play-faults-1.md` (Fault 1g).
- **summary:** the Bowling ball, the Baseball and the Tennis ball at its default size are narrower than the barrel admits (0.60 to 0.84 m). They can be put into the barrel, the clock strikes, and nothing happens. The game does not say that the load does not fit.
- **evidence:** Chrome, 25 December 2026: each of the three stays in the barrel for a whole Run without a word; a Soccer ball fires.
- **what it needs:** the words before or at the shot, from the admitted widths that the part declares, for every part with a barrel and not for one.
- **destination:** the playability lane.
- **status:** open.

### The status line cuts off the reason of a refused load (play faults, 25 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-play-faults-1.md` (Fault 1g).
- **summary:** a saved machine that is refused says why in one long line, and the status line shows only its beginning, so the player does not read the reason.
- **evidence:** Chrome, 25 December 2026, a machine saved by another build. Nothing else suffers: six Runs and an own Save and Load after it were clean.
- **destination:** the playability lane.
- **status:** open.

### A flat disc pressed into a narrower ring reads far too deep (blind review of `82ef1e1c`, 25 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-play-faults-1.md` (Fault 1g).
- **summary:** a flat cylinder pressed more than about 10 mm into a thin ring that is narrower than itself reads far too deep, and sideways: 12 mm into the Linear pusher's ring reads 115 mm.
- **evidence:** `HollowContactQuery.CollideCylinderHollow`, the side test on the cylinder's axis. The reviewer's probe found it; no play is known to press two parts that deep into each other. The code is older than this lane's changes.
- **destination:** commit 10 of lane `play-faults` (box and cylinder against hollow solids), directly after the slow-run change.
- **status:** open.

### A long bend that leans slightly on a wide flat face reads up to 9 mm too high (blind review of `82ef1e1c`, 25 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-play-faults-1.md` (Fault 1g).
- **summary:** a bend with a sweep of 120 degrees or more that leans 1 to 2 degrees on a wide flat face has its nearest contact up to 9 mm too high.
- **evidence:** the reviewer's contact probe; no shipped part is known to reach it. The code is older than this lane's changes.
- **destination:** commit 10 of lane `play-faults` (box and cylinder against hollow solids), directly after the slow-run change.
- **status:** open.

### Tab does not lead from the menu button to the parts list (bumper-shape, 26 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-parts-list.md`.
- **summary:** Tab and the arrow keys stay within the panel that has the focus. From the menu button they never come to the parts list, so without a pointer no part can be taken from it.
- **evidence:** Chrome, 26 December 2026, page of `c2dc6485`: after a click on a button in the parts panel, Tab goes through the list and Enter takes a part; from the menu button Tab does not leave the bar. It was so on main (`2715d877`) before this branch.
- **decision:** deferred by the coordinator on 26 December 2026 under Re-review scope (owner decision, 21 November 2026).
- **owner and destination:** slice PLAY-FOCUS of `spec-play-clear.md`, which has taken in the draft `spec-placement-cues.md`.
- **status:** open.

### Several places write the building sentence of the status line themselves (review of `f594ffa6`, 26 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-lesson-goal-hotfix.md` section 9.
- **summary:** `Workshop.BuildStatus` says what fits the moment: a part in hand, a connection begun, a part chosen, or nothing. Only an accepted change that ends an old refusal uses it. Choosing a part, putting one down, Escape (`CancelTool`), going back to building (`SetBuildUi`), beginning a connection, a drag of the gizmo and the phases of a Run each write their own sentence. Each fits its moment today, but a new sentence has to be kept right in several places.
- **what it needs:** the places that mean "what can be done now" use `BuildStatus`; news of a Run and of a drag stays where it is.
- **decision:** deferred by the coordinator on 26 December 2026 under Re-review scope (owner decision, 21 November 2026).
- **owner and destination:** slice PLAY-WORDS of `spec-play-clear.md`, which has taken in the draft `spec-placement-cues.md`.
- **status:** done by PLAY-WORDS, point 4 (`TheLineSaysWhatCanBeDoneWithAPart`, `TheLineSaysWhatCanBeDoneWithATool`, `AnEditPutsTheWordsOfAnUndoAway`, `BackAtBuildingTheLineSaysWhatCanBeDone`).

### The name of the part in hand is empty after an Undo (bumper-shape, 26 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-lesson-goal-hotfix.md` section 10.
- **summary:** after an Undo with a part in hand, the name above the X button of the parts panel is empty. The part stays in hand, the status line says "Click to place" and the next click puts it down.
- **evidence:** Chrome, page of `c2dc6485`. Same cause on main `d3211df5`, by reading: `UndoAsync` calls `Select(null)`, which empties the name, and nothing writes it again.
- **decision:** deferred by the coordinator on 26 December 2026 under Re-review scope (owner decision, 21 November 2026): a new finding after the third pass, outside the last repair and what it directly affects, that breaks no hard rule, no required-now criterion and no gameplay.
- **wording of the rule:** the last sentence of Re-review scope in `_bmad/custom/bmad-loop-protocol.md` lets only "a quality improvement to code or tests" wait, which is narrower than the review repair policy in `AGENTS.md`. The coordinator follows `AGENTS.md`, confirmed the decision knowing this, and reports that the owner has been told.
- **owner and destination:** slice PLAY-WORDS of `spec-play-clear.md` (point 5), which has taken in the draft `spec-placement-cues.md`.
- **status:** done by PLAY-WORDS (`ThePartInHandKeepsItsNameAfterAnUndo`).

### On a slow line a second tab downloads the engine again (tabs during an update, 26 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-honest-loading.md`, section "Repair after publication".
- **summary:** when two tabs open the same new build together, Chrome lets the second one wait for `godot.wasm` only for some time. Then it downloads the file itself, and both tabs become slower. By its tests the page then drops the line about the other tab; that moment was not looked at in Chrome.
- **evidence:** Chrome, a stand-in for Pages with 1,500 kB/s for all answers together and 0.4 s for each, 26 December 2026. With two tabs 0.7 to 1.6 s apart the site was asked twice for `godot.wasm` in each of five runs, and both tabs played after 41 to 55 s. With three tabs it was asked three times: 46, 69 and 69 s. One tab beside a running game took 37 s. It is older than the repair.
- **what it could need:** the downloading tab already holds a browser lock with the build's name, so a second tab could wait for that lock before it asks for the file. It would then also wait for a tab whose download has stalled.
- **decision:** the coordinator decides later (26 December 2026).
- **status:** open.

### The page finds out what its status line says by comparing sentences (PLAY-WORDS, 30 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-play-clear.md`, slice PLAY-WORDS, review point 7 of `b782a007`.
- **summary:** two places compare the text of the status line with a sentence that was kept. `_refusedWords` (`ui/WorkshopPresses.cs`, `ui/WorkshopButtonWords.cs`) tells whether a refusal still stands, and `ShowWaiting` (`ui/WorkshopGpu.cs`) whether its own words are still there. The same sentence written a second time counts as nothing new. The review of `044426dd` found no fault that a player can meet in either.
- **what it needs:** the places read state. `StatusLine.Said` in `ui/WorkshopPage.cs` counts everything the page says, a repeated sentence as well; the words of a button and of a strand in hand use it.
- **a third place since the board edge repair (`9fb885f3`):** `RefreshPhysicsObservation` (`ui/Workshop.cs`) tells a fallen part only when the line does not hold `_refusedWords`. It is meant so: a refusal is read first.
- **decision:** deferred by the coordinator on 30 December 2026 until the board edge repair and PLAY-WORDS have met.
- **owner and destination:** `PLAY-KEEP`, the next slice that changes the status line.
- **status:** done by PLAY-KEEP (31 December 2026). All three places compare `StatusLine.Said`; no kept sentence is left.

### A lesson that the simulation refuses is answered as if a part had been placed (PLAY-WORDS, 30 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-play-clear.md`, slice PLAY-WORDS, found while the words of a refused Load were repaired.
- **summary:** a player who chooses a lesson that the simulation refuses reads "Try another place or setting.", although nothing was placed. `ui/WorkshopPuzzle.cs:31` submits the lesson as an ordinary edit; line 129 does the same with a change of the difficulty.
- **evidence:** read in the code, not seen in the game. No lesson is known that a device refuses.
- **what it needs:** words of their own for these two requests, as `RefusedRequest.Load` has for a save.
- **owner and destination:** `PLAY-KEEP`.
- **status:** done by PLAY-KEEP (31 December 2026): `RefusedRequest.Lesson` and `RefusedRequest.Difficulty` have their own words.

<a id="cylinder-deep-in-a-solid"></a>

### A cylinder deep in another solid can be pushed the wrong way (bench-edge, 30 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-bench-edge.md`; the limit is stated in `docs/design/hollow-sdf-geometry.md` §3, "Flat faces of thin solids".
- **summary:** where a solid cylinder is well inside a box or another cylinder, the contact can say too little depth or point the wrong way, because the deepest edge or rim tells its own shortest way out and not the pair's. The plain case is a thin disc with an edge more than halfway through it.
- **evidence:** the informed reviewer's 60,000 random poses against a distance and depth in double precision. Wrong means that moving by the contact's depth and way leaves more than 2 mm and a tenth of the depth. Of 24,990 overlaps with a box deeper than 1 mm, 2,154 are wrong (3,148 before the slice's kernel repair); of 24,425 between two cylinders, 3,437 (4,488 before). 5,374 of these 5,591 are 20 mm deep or more. Between 1 and 5 mm it is 5 of 685 and between 5 and 10 mm 33 of 993, the same poses in number as before the repair. The blind reviewer's example: a disc of 0.21 by 0.015 m half length, 19.8 mm in a box's edge, is said to be 10.2 mm deep the opposite way. In the implementer's walks out of a round board's edge, in steps of 2 mm, the contact's way sometimes turns back on the step before, from 3 mm deep; out of a straight edge a Weight's body does so only deeper than 60 mm.
- **in play:** the closing reviewer threw a Weight down onto a second Weight that stands at the bench's right edge, 600 times. In 2 throws a Weight sank deeper into the bench's edge than the 5 mm that the design allows (`docs/design/physics-core-and-soa.md`, Temporary Penetration): throw 165 (seed 5365) 19.05 mm, over 5 mm for 17 ticks; throw 230 (seed 5430) 24.55 mm, 51 ticks. In the traced one, 165, it came free by itself and fell as it should. The kernel before the slice's two repairs (57f5d4a3) gives the same depths. Of 400 gentle drops at the edge none passed 5 mm; the deepest was 2.1 mm. The path is `CylinderBoxClosest`. Likely cause, not proven: the direction of the deepest contact switches by about 90 degrees while the depth grows. Since the end of a cylinder on a box is held at four points of its rim (the slice's last repair) none of the same 600 throws passes 5.5 mm. That does not close this entry: `CylinderBoxClosest` is unchanged, and the poses are judged as before.
- **to reproduce:** the standing Weight is upright up to 0.3 m inside the edge at x = 8.4 m; the other starts 1.6 to 2.6 m above the bench top within 0.5 m of it in x and z, turned at random, at up to 6 m/s downwards and up to 2 m/s in x and z. Throw n draws from `new Random(5200 + n)`. The probes `ZrBcMany.cs.txt` and `ZrBcTrace.cs.txt` are in the git-ignored `.tools/bench/` of the bench-edge worktree.
- **also from it, a standing Weight that never sleeps (ENGINE-RANDOM-MACHINES, 1 January 2027):** a standing Weight slides into the corner of a floor and two walls, where the floor slab ends exactly at the walls' faces. 360 directions, 10 s each. Where the floor runs on under the walls, all sleep on the engines of `4e220e71` and later.

  | Engine | Awake, floor ends at the walls | Awake, floor runs on |
  | --- | --- | --- |
  | `8159c01b`, live | 36 | 32 |
  | `4e220e71`, cylinder reach repaired | 0 | 0 |
  | `72383da6`, friction memory repaired too | 0 | 0 |
  | `83014abf`, with the slice's repairs | 23 | 0 |

  - **Trace, directions 270 and 90 degrees on `83014abf`:** the Weight is 1.3 to 1.4 mm in the floor and 0.188 mm in the wall. Every 17 to 20 ticks (at 110, 127, 144, 162 and at 104, 121, 138, 156) all its floor contacts are gone for one substep. It falls 0.04 mm, and the slow push out of the floor begins again.
  - **Cause:** the way out past the floor's edge is as short as the overlap with the wall. When the floor contact claims no more than that, its depth is cut to it (`NoDeeperThan` in the cylinder and box query). The slice's repairs do not make this, they let the Weight rest 0.188 mm in the wall, where before it stood clear of it.
  - **In play:** nothing shows. From 10 to 30 s the awake ones move 0 mm sideways and 0.11 mm up and down, and neither tilt nor turn; on the live engine 0.84 mm up and down. They only keep costing time.
- **why it can wait:** it is rare, it was there before the slice, and a start with parts in each other is refused.
- **what it could need:** the pair's own depth where a feature's way does not free the pair, for two cylinders as for a cylinder and a box.
- **owner:** a new slice, `ENGINE-CYLINDER-BOX-EDGE`, among the next contact repairs.
- **decision:** the coordinator, 30 December 2026: it does not block; recorded here.
- **status:** open.

### A loaded cylinder creeps on a sloping box (bench-edge, 30 December 2026)

- **source_spec:** `_bmad-output/implementation-artifacts/spec-bench-edge.md`; found by the closing reviewer of `739c87d8`.
- **summary:** a cylinder of 1 kg stands on a fixed box that slopes by 8 degrees, friction 0.5, with a box of 1.5 kg on top. In about a third of the set-ups it slides slowly down and never comes to rest. The design allows 2 mm in 60 s (`docs/design/physics-core-and-soa.md`, Creep).
- **evidence:** 60 set-ups, radius 8 to 35 cm, 8 s each. 21 are still awake at 8 s, and the farthest has moved 11.4 mm since the 2 s mark. On a plane with the same slope it is 0 of 60, and without the load 0 of 60.
- **older than the slice:** main `40e465fa`, without this slice, gives 21 of 60 and up to 11.7 mm; `f6bec17e` the same.
- **also seen:** on level boxes a few standing cylinders stay awake, 6 of 840 set-ups against 3 of 840 before the slice; each moves less than 0.15 mm in 6 s.
- **to reproduce:** `Stand` in the reviewer's probe, `ZzCap.cs.txt` in the git-ignored `.tools/bench/` of the bench-edge worktree. Set-up n draws from `new Random(100 + n)`.
- **cause:** not examined.
- **owner:** `ENGINE-HEAP-CREEP`, the repair of bodies that creep at rest. Its notes are so far only on the branch `prototype/rows-in-place` (`prototype-notes/story-engine-heap-creep.md`).
- **decision:** the coordinator, 30 December 2026: it does not block; recorded here.
- **status:** open.

### A kick near the foot of a Ramp is a little slower than in the game before it (strong parts, 30 December 2026)

- **source:** the closing repair of the strong parts, on the blind reviewer's scenes.
- **summary:** an upright Bumper at 8 m/s stands on the bench just past the foot of a Ramp. In some of these scenes the Basketball leaves slower than on main `8b58acd9`, and the store is charged more.
- **evidence:** 0.9 m past a 30° foot, 30 December 2026: 5.00 m/s and 22 J charged on main, 4.80 m/s and 32 J charged here. The two charges do not measure the same thing: main charges a kick at its target speed, this slice charges the energy the kick gives. So they do not show that a kick now uses more energy. The difference in speed at the foot is at most 19 %, and the store is then empty.
- **what it could need:** one of these kicks traced on both builds, with the energy given measured in the same way on both. Why the ball is slower is not known.
- **decision:** the slower kick is accepted by the coordinator (30 December 2026).
- **status:** open.

### A Tennis ball leaves a Bumper at a Ramp's foot faster than its strength (strong parts, 30 December 2026)

- **source:** the closing repair of the strong parts, on the blind reviewer's scenes.
- **summary:** a Tennis ball kicked by an upright Bumper at 8 m/s, 0.56 m past the foot of a 30° Ramp, leaves at 10.63 m/s and empties the store. On main `8b58acd9` it leaves at 12.67 m/s.
- **evidence:** the reviewer's placed scenes, 30 December 2026. From 0.7 m on, the same ball leaves at 8.0 to 8.9 m/s, as on main.
- **what it could need:** this kick traced. The target speed is measured along the contact normal, so a ball that leaves at an angle to it can be faster; whether that explains this case is not known.
- **decision:** recorded by the coordinator as an open question (30 December 2026).
- **status:** open.

### A box shot down onto a rough floor is gripped less than full sliding friction would (strong parts, 30 December 2026)

- **source:** the new check of `ShotEnergyTests` in the strong parts, then worked out on paper at the coordinator's request; no trace was run.
- **summary:** a 1 kg box of 0.25 m, shot at 45° down along a floor with a friction of .5 from a 114 J store, leaves at 12.15 m/s. On a smooth floor it leaves at 15.10 m/s. Full sliding friction would leave .71 of that, 10.68 m/s; the box keeps .80.
- **not the cause:** the rule that a kick's friction is not carried into the next substep ([kernel contract](../../docs/design/physics-core-and-soa.md#kernel-contract)). After the shot's own substep the floor carries only the weight, so correct friction takes at most .5 · 9.81 / 480 = .010 m/s in each substep, .03 m/s in the three that are left. The missing 1.47 m/s belongs to the shot's own substep.
- **cause, by the arithmetic:** the Kick pass solves friction in one sweep between two exact solves, and the second does not correct it.
  - The sweep takes the box as free to turn. Its contact then stops sliding with 1 / 2.5 = .4 of the push along the floor, less than the .5 that friction allows. The exact solve after it holds the box flat, so it slides on, but friction is not raised again.
  - The sweep also sees only the push of the first exact solve, which stops at the target speed (16.97 N·s along the floor). The push then grows to 19.49 N·s against the friction.
  - So friction is .4 · 16.97 = 6.79 N·s of 19.49, .348 and not .5. The 114 J then give √(228 · .652) = 12.19 m/s, and the weight's friction over the four substeps takes .04: 12.15 m/s, as measured. The same sum for the ball of `ABallShotAlongARoughFloorRolls` gives 12.85 m/s and a rim speed of 12.10 m/s; measured 12.84 and 12.11. Worked out on paper from three measured speeds; no run traced.
- **what it could need:** friction solved again after the push has grown and the box is held flat. That is a change to the kernel's single sweep, so it belongs with the contact slice below. No visible fault is known: the box is a little faster than it should be, and the store still pays for all it gives.
- **status:** open.

### Balls pinched together gain energy in ticks without a kick (strong parts, 30 December 2026)

- **source:** the blind review of the strong parts at `5273e2d7`, which saw gains of at most 1.7 % in 3 random scenes; measured further in the closing repair.
- **summary:** now and then the energy of a few balls rises in a tick in which no store pays. It needs no store at all, so it belongs to the contacts and not to the kick. In the traced cases a heavy ball turns fast against a light one or in a corner, and both its speed and its spin grow.
- **evidence:** 400 random scenes of 3 to 8 balls of 0.02 to 20 kg, thrown at up to 20 m/s among fixed bodies in a closed box **without any store**, 400 ticks each, 30 December 2026: in 19 scenes, 42 ticks in all, the energy rose by more than 2 %, at worst by 22.5 % (seed 177: 29.8 J, tick 110; seed 199: 165.7 J, tick 89). A light ball can gain much speed: 0.03 kg goes from 1.9 to 22 m/s in one tick (seed 178). Main `3ad98036` gives the same figures in the same scenes, so the published game has the fault. In 1,320 scenes with stores the same fault shows two or more ticks after the last kick, on main in 36 scenes and here in 30 ([run log](run-logs/strong-parts.md)).
- **saved scenes:** seeds 197 (ticks 36 to 42, at most 46.65 J of 582 J), 191 (tick 77, 46.10 J of 783 J), 217 (tick 24, 40.77 J of 520 J), 199 (tick 89, 37.30 J of 166 J) and 178 (tick 10, 29.10 J of 544 J) of the scenes without a store, built by `Machine(seed, false)` in [the saved probe](evidence-strong-parts/GainCompare.cs.txt); and seed 11 with stores, `Machine(11, true)` (ticks 160 to 162: 31.65, 52.73 and 13.01 J of 542 J).
- **traced (seed 11):** a ball of 0.034 kg in the corner of two walls is pressed by a ball of 12 kg that spins fast. All of the gain is work of the friction rows in the Relax pass, at the light ball's contacts with both walls and with the heavy ball: their impulses hardly change from substep to substep while the sliding turns round, so friction pushes along the motion. Nearly all of the energy goes to the heavy ball. The normal, rolling, bounce and kick parts add nothing.
- **also for this slice, kicks that pay almost nothing:** when other bodies touch the ball, now and then a kick pays under 2 % of what the same kick pays on the ball alone: 12 of 10,462 random runs at `80a91517`, 25 at `5273e2d7`. Three of them would have paid a real kick alone: seeds 1939 (51 J) and 3368 (14.7 J) with fixed kickers, and 4216 (29.5 J) with moving ones. A player would see a kick missing now and then in a pile. The scenes are the blind reviewer's, `Neighbours(movingOwner)` in [the saved probe](evidence-strong-parts/Neighbours.cs.txt). The cause was not looked for, and it may not be the one below.
- **decision:** its own contact slice, high in the order (coordinator, 30 December 2026).
- **status:** closed by ENGINE-RANDOM-MACHINES (1 January 2027, [contract](spec-engine-random-machines.md)). The re-solve was not the cause. Friction carried over from the substep before pushed on after the sliding had turned round, or after the contact had parted. Both are repaired in the one law, and the saved probe finds no such gain left: 0 of 400 scenes without stores and 0 of 1,320 with them, in ticks without a kick. The weak kicks are in [the next entry](#engine-loaded-kick).

<a id="engine-loaded-kick"></a>

### ENGINE-LOADED-KICK: a kick under a load sometimes pays only part of what it should (random machines, 1 January 2027)

- **source:** the traces of the weak kicks named in the entry above, and `RandomMachineTests.AKickerPaysForAPressedBallInACrowdAsForTheBallAlone`.
- **summary:** a kicker that is pressed by a ball under a load spends less than on the ball alone in a few cases. A player would see a weak kick now and then in a pile. No kick that is really pressed pays nothing.
- **most of the old cases are no fault:** in 11 of the 12 dead kicks of the old count the ball did not press the kicker in that tick, so there was nothing to pay for (1939 presses another weak kicker instead).
- **scenes left:**
  - Seed 35 of the test, the one seed from which it asks less than half the share, only that the kick is not dead: a ball of 0.034 kg under balls of 0.18, 2.8 and 1.2 kg. It pays 0.123 J, alone 0.319 J. The push of the second solve, 0.609 N·s, is estimated from the first solve, but two more contacts close in the second, so the ball reaches only 0.40 m/s.
  - `Neighbours` ([the saved probe](evidence-strong-parts/Neighbours.cs.txt)), seed 2159, fixed kickers: 0.235 of 2.25 J and 24.9 of 100.2 J. The second solve is not taken, because the first pays more in all.
  - Seed 5309: 0.84 J, alone 11.0 J. The ball is pinched between two kickers, and the push of the first drives it away from the second.
  - Seed 2491, moving kickers: 1.59 J, alone 5.28 J, and 0.017 J, alone 1.32 J. Two light moving kickers push each other and the crowd.
- **cause:** the limit of the design, not a slip in the code: a group with a kick is solved at most twice, and the better paid of the two results stands ([at most two solves](../../docs/design/physics-core-and-soa.md#kick-solves)). One trace each; no other cause was found.
- **what it could need:** a better estimate of the push when more contacts close in the second solve. A third solve costs every kick in a crowd.
- **with it:** the choice of four contact points of a manifold starts from the deepest (`ReduceManifold`), so among points of nearly equal depth rounding decides which four are kept.
- **owner:** ENGINE-LOADED-KICK, scheduled with the next solver slice, together with ENGINE-SOLVER-STALL and ENGINE-SPIN-REST.
- **status:** open.

<a id="wheel-depth-in-corner"></a>

### A wheel sent into a corner goes deeper into a surface than the design allows (random machines, 1 January 2027)

- **source:** seen by the builder of the cylinder repair `4e220e71`, measured again for ENGINE-RANDOM-MACHINES.
- **summary:** a wheel of 0.3 m radius, 0.12 m thick and 1 kg slides at 2.1 m/s into the corner of a floor and two walls. Lying flat it goes 7.3 mm into a surface, set down on its rim at 40 degrees 8.2 mm. [Physics Core §7](../../docs/design/physics-core-and-soa.md#game-grade-envelope) allows 5 mm.
- **evidence:** the deepest of 24 directions, 15 degrees apart. A Weight and a can in the same corner stay below 3.8 mm.
- **not changed by the repairs:** 7.29 and 8.14 mm without those of ENGINE-RANDOM-MACHINES, 7.26 and 8.20 mm with them.
- **cause:** not traced.
- **owner:** none yet; the contact of cylinders.
- **status:** open.

<a id="second-push-moves-nothing"></a>

### Most second solves of Push change nothing that shows (random machines, 1 January 2027)

- **source:** the cost analysis of ENGINE-RANDOM-MACHINES.
- **summary:** where a contact has let go, its kept friction leaves Push and Push is solved a second time ([design](../../docs/design/physics-core-and-soa.md#let-go)). In a settling pile that friction is mostly too small to move anything.
- **evidence:** a pyramid of 30 Weights, seven starts of 30 s each, about 3,300 second solves a start. In 78 % the friction moves no body by more than one rounding step of its place in the substep. In another 15 % it stays below the speed at which a part counts as resting, and in 7 % it is above it.
- **seldom now:** these counts are from before `960eed6e`. Since then a contact counts as gone only when it is open as well, and in the same seven pyramids the worst tick holds no second solve. Nothing was counted again.
- **what it could need:** a way to tell beforehand that the second solve changes nothing, without a threshold that lets a body be pulled along.
- **owner:** none yet.
- **status:** open, low.

<a id="engine-solver-stall"></a>

### ENGINE-SOLVER-STALL: solves of an almost straight bridge end early, and friction kept as a direction in space waits on it (random machines, 1 January 2027)

- **what it delivers:** two changes together. The exact solver no longer stalls on a weak pivot, and friction is remembered as one direction in space (`45f80d48`, taken back on `random-machines`). Without the first, the second keeps a loaded bridge awake.
- **source:** the bridge of `StoppedSolveTests.AStoppedSolveHoldsTheHingesOfALoadedBridge` from seed 3, which stays awake with `45f80d48`; traced in [R10 and R11](run-logs/spec-engine-random-machines.md).
- **since the contacts of boxes keep their names** ([R14](run-logs/spec-engine-random-machines.md)): seed 3 has no stopped solve any more and sleeps, so the test takes other seeds. Solves still stop in 97 of 200 such bridges, and 34 are awake after 2 s (100 and 37 with the old names). None sags or falls. Everything below was measured with the old names.
- **summary:** planks hinged in an almost straight line between two fixed posts and loaded with boxes keep trembling, because one exact solve after another ends early as a stall. At rest the state handed back leaves contacts closing at up to 18 mm/s, and while boxes land up to 0.54 m/s (below). A player would see the bridge stay awake and, close up, tremble.
- **during a landing it is much worse, and a player sees nothing of it** ([R15](run-logs/spec-engine-random-machines.md)). The six starts of the test, every stopped solve read: 139 stops, all stalls, all finished from the loads reached. In 11 a contact or hinge is left moving more than 0.01 m/s past its target, all in the first 37 substeps. From 0.25 s on none is above 0.00004 m/s.

  | Start | Most that a stopped solve leaves, m/s | Widest hinge, mm | Stops |
  | --- | --- | --- | --- |
  | 0 | 0.018 | 0.032 | 1 |
  | 1 | 0.116 | 0.212 | 3 |
  | 2 | 0.002 | 0.001 | 109 |
  | 6 | 0.038 | 0.017 | 15 |
  | 9 | 0.543 | 0.945 | 7 |
  | 10 | 0.001 | 0.002 | 4 |

  After 2 s every hinge is shut again (0.000 mm).
- **start here: start 9, substep 23, Push.** The stalled solve hands back a state that is worse than the one it was given: 0.276 m/s missed on entry, 0.543 after it. Relax, which stalls too, brings that to 0.064.
  - The bodies: four planks of 1.089, 0.354, 1.155 and 0.640 kg from left to right, and on each the box that lands on it, 15.954, 13.263, 0.224 and 3.059 kg, at 0.23 to 0.31 m/s.
  - The row that misses by 0.543 is the upright row of the hinge between planks 3 and 4. The one between planks 2 and 3 misses by 0.230, the one at the right post by 0.131.
  - The loads that the solve returns, in N·s for the substep: along the line every hinge pulls with 3,237 (6,018 in Relax). The upright hinge rows carry, from left to right, 2.95, 1.11, 0.49, 0.15 and 0.22; the corners of the four boxes together 2.69, 1.30, 0.11 and 0.57. So the pull along the line is a thousand times what the bridge carries, and the smallest error in it outweighs the upright loads. Start 1, substep 23, shows the same with a pull of 353.
  - To read it again: replay the substep as that test does, and print the rows of the view.
- **evidence:** 30 bridges, 8 s each: 26.2 stalls in 1,000 solves, and 1,497 of the 2,019 stopped solves leave a row missed by more than 1 mm/s. Seed 3 does not sleep in 8 s. In the other scenes stalls are rare: 0.1 in 1,000 in a heap of 40 balls, none in the pyramid or in the random machines.
- **cause, traced:** in such a line one hinge row is almost dependent on the others. Eliminating by it makes the running magnitude of the contact rows behind it about 4,000 times larger than the rows. The rank decision measures by that magnitude, and a front looks only at the part of a row on its own body. It throws away parts of up to 4 % of a row that is independent as a whole. The face is then solved wrongly, the loads go downhill, and a face from before comes back. It is no tie, and the friction memory of `45f80d48` gives no inconsistent row; it only brings seed 3 into such poses.
- **friction memory, open again:** the friction of a contact is kept from one substep to the next as two numbers along two directions. The directions are chosen anew from the normal in each substep, and a tilt of less than a degree makes them change places. What held a body along x then pushes it along z. Seen before `45f80d48`:
  - a box pushed along x on a level box gets 6 mm/s along z at once;
  - a cube on a box, on a 15° ramp that faces a corner of the room, slips 6 mm in a minute;
  - a ball held on a loose plate on a 2° ramp is turned across the ramp;
  - walls of thirty Dominoes stand 5 to 36 mm out of their plane a second after they land, and a wall of flat boxes 2.4 mm. Another 0.75 mm of the flat boxes came from the landing itself and stayed with the repair.
  - The tests for these came with `45f80d48` and left with it; the patch holds them. They are `ABoxPushedAlongXGetsNoSpeedAlongZ`, the 135° row of `AStackOnARampWithinItsFrictionAngleDoesNotCreep`, `ABallHeldByItsRollingResistanceOnALoosePlateIsNotTurnedAcrossTheRamp` and `AWallOfDominoesDoesNotLeaveItsPlaneWhileItLands`.
  - The friction rows of a taut strand's ends (`StrandFriction`, 2 January 2027) choose their two directions in the same way, so this touches them too.
- **tried in the solver, all three dropped** (figures in R10 and R11):
  - *Attempt 1:* never drop such a part. Bridges: 3.4 stalls in 1,000, and seed 3 sleeps at tick 188.
  - *Attempt 2:* the same, and rank measured by the row's own norm. Bridges: none, and all 30 sleep.
  - Both break `RedundantContactTests`. Of 1,000 leaning stacks only 3 end early, where the solver as it is ends 178. But in one of the 3 two boxes are left approaching at 0.15 m/s instead of 8.8 mm/s at most, and a stack gains 43 mJ in the next second instead of 0.1 mJ. Traced: the face is right there and its loads are inaccurate.
  - *Attempt 3:* attempt 2, its loads refined up to six times against the rows as given, and the best state handed back on a stop. This cures the leaning stacks and the bridges. In 48 heaps of 40 balls it leaves 104 rows missed by more than 1 mm/s where the solver as it is leaves 93, and 8 of them by more than 30 mm/s where there is none today. Ordinary machines cost up to 13.6 % more.
- **what it could need:** a way that the weak hinge row does not enlarge the rows behind it, for example by eliminating it on another body. Not tried. Judge heaps by 48 or more starts: on 12 starts attempt 3 looked nine times better than today, by chance.
- **a second way in which the same solver loses time, without stalls: the chosen set of contacts turns over.** Measured in a wall of thirty thin Dominoes, one start, Debug ([R14](run-logs/spec-engine-random-machines.md)):
  - In ticks 57 to 59 a tick costs 1,350 to 2,020 million instructions. In each tick about 250 rows leave the set that carries and about 270 join it, while only 9 to 18 of the 800 contact points of the tick's four substeps have a new name. So it is not new contacts that cause it.
  - A substep has about 200 contact points on 30 bodies, far more than are needed to hold them.
  - A pyramid of 30 Weights behaves the same way: 320 million a tick, before and after the contacts of boxes got lasting names.
  - *An idea to test, not a finding:* when more contacts touch than are needed, the sharing of the load is not unique, and the chosen set changes at the smallest change of the loads. Two things might stop that: a rule that prefers the set that carried in the last solve among equally good ones, or a tiny give in each contact, which makes the sharing unique.
- **two tests to change with any cure that works:** in `StoppedSolveTests` nothing stops any more with attempt 3, so the precondition of the bridge test and the expected end of `AnExactSolveThatBreaksTheEnergyCertificateEndsByTheStopRuleAndLaunchesNoPart` no longer hold.
- **patches** (not in git; in the worktree `lane-random-machines`, folder `.tools/random/`, and gone when that worktree is removed):
  - `friction-direction-45f80d48.patch`; the commit is also on the branch `cylinder-extent`.
  - `Solver.attempt1.clean`, `Solver.attempt2` with `FinalFace.attempt2`: whole files of attempts 1 and 2.
  - `attempt3.patch`: attempt 3 without trace code, with its design text, but with an early finish of the refinement that does badly in the heaps (74 missed rows in 12).
  - `Solver.trace4` with `Ascent.trace3`: all modes behind a switch. `LI_RANK=2 LI_REFINE=6 LI_STOP=1` is attempt 3 as measured.
- **owner:** ENGINE-SOLVER-STALL, scheduled with the next solver slice, together with [ENGINE-LOADED-KICK](#engine-loaded-kick) and [ENGINE-SPIN-REST](../planning-artifacts/epics.md).
- **status:** open.

<a id="heap-stays-awake"></a>

### A heap of balls in a tray often never sleeps (random machines, 1 January 2027)

- **source:** found while the test of such a heap was examined in ENGINE-RANDOM-MACHINES ([R12](run-logs/spec-engine-random-machines.md)). Older than that slice.
- **summary:** 40 pool balls dropped in five layers into a tray come to rest to the eye, but in two starts of three the heap is still awake after 20 s. Nothing shows, except in start 17, where one ball turns on its place.
- **evidence:** 48 starts: 33 awake on the live engine `79bf418b`, 33 with the repairs of this slice, 25 with the friction memory of `45f80d48` too. From the 10th to the 20th second no ball moves more than 1.73 mm, except in start 17: 9.5 mm, with a ball that spins at 0.39 rad/s. That is more than the 8.9 mm the test allows; the test takes the first four starts.
- **what it costs:** an awake heap takes 38 to 63 million instructions a tick, a sleeping one 1.0 (16 starts, Debug, 12 awake). That is about 2 to 3 ms of the 8.3 ms of a tick for as long as the game runs.
- **no test asks for sleep now:** `RestingIslandTests.AHeapOfBallsInATrayFallsAsleep` did, from one start that slept by chance. It is now `AHeapOfBallsStaysInItsTrayAndComesToRest`. The repair brings the assertion back.
- **to reproduce:** the starts of that test; start n sets every ball off by up to a fiftieth of its radius with `new Random(n)`.
- **cause:** not traced as a whole. The friction memory is a part of it, as the 25 show.
- **owner:** [ENGINE-SOLVER-STALL](#engine-solver-stall) for the friction memory, `ENGINE-HEAP-CREEP` for what creeps at rest, and [ENGINE-SPIN-REST](../planning-artifacts/epics.md) for spinning balls, whose acceptance already holds "a pile of balls sleeps".
- **status:** open.

<a id="thin-wall-cost"></a>

### A wall of thirty thin Dominoes runs slowly until it sleeps (random machines, 1 January 2027)

- **source:** the closing measurement of ENGINE-RANDOM-MACHINES, with the Domino of `594d2c55` ([R12 and R14](run-logs/spec-engine-random-machines.md)).
- **summary:** thirty thin Dominoes laid as a wall stand, where the thick ones fall. Until they sleep, after about 1.4 s, a tick takes 710 to 790 million instructions on average (Debug) and 1,900 to 2,320 at worst. In Chrome the first 1.4 s of the Run take about 11 to 12 s of real time, at 0.05 to 0.17 of real time for most of it, and after that the wall keeps real time (three runs, 2 January 2027, Release build of `dd26ff00`, load average of the Mac 23 to 55). The page says "Running slowly" meanwhile. What a quiet Mac does was not measured.
- **first acceptance figure of the next solver slice:** this wall in Chrome. To repeat it, serve a Release bundle with `tools/Preview`, copy [the script](evidence-random-machines/chrome.ts.txt) to `.tools/chrome-pace/chrome.ts` and run `npx --yes --package=tsx@4.23.15 tsx .tools/chrome-pace/chrome.ts http://127.0.0.1:<port>/ 25 .tools/chrome-pace/out _bmad-output/implementation-artifacts/evidence-random-machines/wall_live.save`. It prints the speed of each second. `wallhit10.save` beside it is the wall of 10 that a ball hits.
- **160 million a tick was too high a limit:** it was assumed to be what the browser manages in 8.3 ms. The wall of 10 that is hit stays below 106 apart from short stretches, and still fell to 0.7 to 0.9 of real time on the loaded Mac.
- **what a player usually builds is cheaper:** a chain of 20 that a ball knocks over, and towers and walls of 6, 10 and 15 that lie. None has a tick above 97 million ([table](run-logs/spec-engine-random-machines.md)). The chain and the wall and tower of 10 keep real time in Chrome.
- **a wall of 10 that a ball hits stays awake** (15 s watched from three starts with these names and with the old ones, 30 s with these), and goes on costing 42 to 106 million a tick, with single stretches of 5 to 7 ticks above 160. The wall lies still. The ball rests against it and turns on its place at 3 to 10 mrad/s, which the rest rule counts as moving. That is [ENGINE-SPIN-REST](../planning-artifacts/epics.md).
- **cause of the big wall, traced in part:** Dominoes that lie flat on each other touch in far more points than are needed to hold them, and the solver changes the set that carries again and again. The measurements are in [ENGINE-SOLVER-STALL](#engine-solver-stall), under "the chosen set of contacts turns over". Why the set changes is not proven.
- **what the slice did about it:** the contacts of two boxes keep their names while the boxes rock. Before, a tick renamed 188 points on average in this wall, now 12. That takes a part of the cost away: 950 to 1,370 million a tick before, 710 to 790 now.
- **also seen:** in the first second the eight walls stand up to 2.3 mm out of their plane (live engine 2.4 mm), and 0.6 mm with the friction memory of `45f80d48`. That part belongs to [ENGINE-SOLVER-STALL](#engine-solver-stall).
- **owner:** an engine slice of its own, next in line (coordinator, 1 January 2027). The thin Domino is published before it, on the condition that the chain and the walls of up to ten run in about real time in Chrome. The coordinator took the figures above as meeting it (2 January 2027): at 0.7 to 0.9 a player sees a slightly slow Run.
- **status:** open.

<a id="rim-in-corner-awake"></a>

### Weights and cans set down on their rim in a corner often never sleep (random machines, 1 January 2027)

- **source:** seen by the builder of the cylinder repair `4e220e71`, measured again for ENGINE-RANDOM-MACHINES.
- **summary:** a Weight or a can slides on its rim, at 40 degrees, into the corner of a floor and two walls. After 10 s about half are still awake. They still lean, and turn on at up to 3.2 rad/s; the fastest moves at 0.26 m/s.
- **evidence:** of 24 directions each, 10 Weights and 11 cans are awake, and 2 of 24 wheels. Lying ones sleep. Of the standing ones one Weight does not; that is another fault, traced in [the entry on a cylinder deep in another solid](#cylinder-deep-in-a-solid).
- **hardly changed by the repairs:** without those of ENGINE-RANDOM-MACHINES 11 Weights, 13 cans and 2 wheels are awake, the fastest at 0.32 m/s.
- **cause:** not traced. [ENGINE-SPIN-REST](../planning-artifacts/epics.md) is near it, but these turn about a slanted axis and not on one point.
- **owner:** none yet; look at it with ENGINE-SPIN-REST.
- **status:** open.

### A settling pile of 256 bodies is 20 to 110 times too slow for a running game (strong parts, 30 December 2026)

- **source:** the cost measurement of the strong parts' second Kick solve ([run log](run-logs/strong-parts.md), entry 2). The pile has no kick.
- **summary:** a tick of the 256-body mixed pile costs about 10 ms while the pile falls and lands, and 0.18 to 0.92 s from about 3.5 s on. A tick has 8.3 ms. Main `3ad98036` and this slice cost the same to about 1 %, so the published game has it.
- **evidence:** main, milliseconds per tick, average of each quarter second (native Debug build, one thread, the least of 3 repeats per tick):

| from | 0 s | 0.25 | 0.5 | 0.75 |
|---|---|---|---|---|
| 0 s | 0.4 | 8.9 | 11.8 | 9.8 |
| 1 s | 10.0 | 10.1 | 8.8 | 9.3 |
| 2 s | 8.5 | 8.8 | 9.0 | 10.5 |
| 3 s | 15.8 | 36.2 | 178.9 | 235.2 |
| 4 s | 438.4 | 455.8 | 626.9 | 919.7 |
| 5 s | 476.5 | 548.3 | 525.5 | 488.6 |

- **before and after the rise** (one run of this slice's build): at tick 330 (2.75 s, 8.6 ms) there are 672 contacts, 168 awake bodies and 42 islands of at most 4 bodies and 20 rows. At tick 390 (3.25 s, 21.0 ms) there are 972 contacts, 216 awake bodies, and a largest island of 36 bodies and 195 rows. From tick 424 to 426 (3.55 s) the largest island doubles from 80 to 160 bodies and the tick goes from 56 to 123 ms. At tick 480 (4 s, 291 ms) there are 1,532 contacts, 252 awake bodies, and one island holds 248 bodies and 1,875 rows.
- **in the browser:** not seen. None of the slice's Chrome scenes has a large pile; the machine of 142 standing parts runs its 30 s in 30.0 s.
- **reproduce:** [the saved probe](evidence-strong-parts/Pile.cs.txt), with its scene, its command and the ticks around the rise. The scene has no random part.
- **cause:** not examined.
- **home:** [ENGINE-LARGE-ISLAND](../planning-artifacts/epics.md). Its [first slice](spec-engine-large-island.md) (31 December 2026) takes the first 3 s of a pile that is set off a little from 1,752 to 316 G instructions. That is still far too slow to play with. Its next slices go on.
- **status:** open.

### The solver kernel's namespace lint rule goes quiet if the kernel moves (lint through Anvil, 30 December 2026)

- **source:** Verification Gap, in the review of the lint slice published at `486c641e`.
- **summary:** `row-kernel-namespace.yml` names the kernel's folder. If the kernel moves and only the other rules' paths are updated, this rule matches no file and reports nothing, so kernel code in the wrong namespace would pass the lint.
- **evidence:** read from the rule; the kernel has not moved, and the rule works today.
- **likely home:** the slice that moves the kernel, or the next change to the lint rules, with a check that each rule's paths match at least one file.
- **owner:** the lint lane.
- **status:** open.

### An error Godot prints during the export does not fail the publish (npm pack repair, 30 December 2026)

- **source:** Verification Gap, gap 4 in the review of the npm pack repair.
- **summary:** the 2dog export runs with `IgnoreStandardErrorWarningFormat="true"`, so a Godot error that leaves the exit code at 0 passes unnoticed.
- **evidence:** read from the package's build file. The publish log of `a0a51094` and the CI log of `486c641e` hold no such error.
- **what protects the game now:** the check on the exported pack refuses a missing scene, icon or glyph.
- **likely home:** the next change to the publish step.
- **owner:** the lint lane.
- **status:** open.

### A bench test fails now and then on two errors of Godot's test renderer (plain words, 31 December 2026)

- **source:** the implementer's run of the affected classes, on the merge of `9fb885f3` into `play-words`.
- **summary:** a test of `PalettePlacementTests` can fail on two errors that Godot prints together: `Parameter "material" is null` (`material_set_shader`, in the dummy renderer that the tests use) and `Condition "p_elem->_root != this" is true` (`self_list.h`). No check of the test itself fails.
- **evidence:** `APressWaitsForTheAnswerAndIsThenDone(RefusedEdit, Configure)` failed so in one run of 4,930 tests. The same two errors failed `EveryPartCanBeStoodOnTheBench(FrontDrag)` on 26 December in the bumper lane, in a run of 761 tests, so the fault is older than this merge and is not tied to one test.
- **cause:** not shown. The two errors fit a material that is freed while another thread makes one: [the draw-on-change record](spec-draw-on-change.md) found that Godot calls `material_set_shader` when it destroys a material, and that the garbage collector decides when. In that case the game's renderer could meet the same order of events; it has not been seen there.
- **tried by PLAY-KEEP (31 December 2026), without showing the two errors:** a second thread that forces one collection after another, first while a bench test places and undoes every part of the catalogue (3 rounds of 60 s, 3,510 parts, 21,895 collections), then while the test makes, copies and drops bare materials (2 rounds). In round 2 of the materials (120,000 made, 11,759 collections) there were 1,272 errors, all "Handle is not initialized" from Godot's C# bridge; so were the 22 errors of the parts. That is a fault of collecting at full speed beside the binding, not this one, and it hides whatever comes after it. The trial is not kept.
- **a crash that fits (1 January 2027, 17:23, load average about 70), on branch `csharp-style-rules`:** a process of `CuriousContraptions.tests` ended with code 139, SIGSEGV at address 0x4, on .NET's finalizer thread. It is the first report here that shows a finalizer calling into Godot.
  - Report: `CuriousContraptions.tests-2027-01-01-172339.ips` in `~/Library/Logs/DiagnosticReports`. Frames from the top: `libgodot-debug.dylib` at offset 46290180, two managed frames without a name, `CallDescrWorkerInternal`, `DispatchCallSimple`, `FinalizerThread::FinalizeAllObjects`, `FinalizerThreadWorker`.
  - Classes in that process: six tests of `PartRegistryTests` and six of `RunCommandOrderTests` had passed. `RunCommandOrderTests.APressBeforeTheLastAnswerIsShownAtOnceAndThenDone(Cut, Resume)` was running. Neither of the two tests that the branch had changed in these classes had run there.
  - Repeats: `RunCommandOrderTests` alone passed three times (67 each), and `PartRegistryTests` with three other classes once (151). The two classes were not run together again.
  - Not proven: the cause, whose finalizer it was, and that the fault is older than the branch. Six earlier reports with Godot loaded (25 December 17:45, 17:46 and 20:33, 30 December 11:41, 31 December 05:24, 1 January 14:57) all ended on the test thread, with other frames.
- **what the code shows:** a part's own copies of materials are released on the main thread when the part goes (`PartOpacity.Release`). The materials that the art, the shadows and the turning ring make are left to the collector.
- **next idea:** a native breakpoint on the two messages while the affected classes run, so that the stack names the material and the thread. Only then change who frees it.
- **likely home:** a slice of its own on who frees the materials that the parts make.
- **owner:** PLAY-KEEP made the first tries; the slice named above goes on.
- **not this fault:** the crash of 1 January 2027, 20:49, in a commit check. It has an entry of its own, the next one.
- **status:** open.

### A commit check failed once because a `dotnet` process crashed after the last gate test (1 January 2027)

- **source:** the first attempt to commit `573d5184` on `csharp-rules-2`, step `csharp-gate-tests` of the commit check.
- **summary:** the step ended with code 1 and "Test host process crashed", although every test in it had passed. The commit was refused, and no test was named.
- **evidence:**
  - The step's output: "Passed! Failed: 0, Passed: 184, Skipped: 0, Duration: 31 s", then "The active test run was aborted. Reason: Test host process crashed". It runs `CSharpStaticGateTests` and `WorkshopUiFailureTests`; the output does not say which test ran last.
  - Report: `dotnet-2027-01-01-204934.ips` in `~/Library/Logs/DiagnosticReports`. Process `dotnet`, started 20:48:41, ended 20:49:33, load average about 65. SIGABRT ("abort() called") on thread 18 of 23, a worker of .NET's thread pool.
  - Frames from the top: `__pthread_kill`, `pthread_kill`, `abort`, then in `libcoreclr.dylib` `PROCAbort`, `TerminateProcess`, `SfiNextWorker`, `DispatchExSecondPass`, `DispatchManagedException` and `IL_Throw`, then five managed frames without a name. So a C# exception was thrown on a pool thread, nothing caught it, and .NET ended the process.
- **why it is not the crash of 17:23 in the entry above:** that one was SIGSEGV at address 0x4 inside `libgodot-debug.dylib`, on the finalizer thread. Here no frame of any thread lies in `libgodot`.
- **which program:** the host that `dotnet test` starts, and not the program with the tests. "Test host process crashed" is what `dotnet test` says of that host. The tests run in a process of their own, whose reports are named `CuriousContraptions.tests` and show a thread "2dog test thread"; this report has neither. The host runs code of Microsoft and xunit only, none of ours.
- **cause:** probable, from reading xunit 3.2.2; the report names neither the exception nor the managed methods. The host answers every line that the test program prints, by a write to its input (`TestProcessLauncherAdapter.Run`, a lambda on a pool thread without a catch). The program can already have ended when the last answer is written, more easily on a loaded computer. The write then fails, and .NET ends the host. xunit 4.0.4 has the same unguarded write, so an upgrade is no repair.
- **why no output names the exception:** `dotnet test` keeps only the first 8192 characters of the host's error output. The start messages of the Godot tests fill them, and everything after is dropped.
- **repeats:** the second attempt, on the same staged files, passed. `Retired/dotnet-2026-12-31-065708.ips` is very probably the same fault: a pool thread, after five minutes, with an equal distance between its last two managed frames. Five other `dotnet` reports (31 December 23:10, 23:19 twice and 23:37, 1 January 00:28) end in an exception that nobody caught, but on other threads and within a second or so; what those programs were is not known.
- **repair:** let the step start the test program itself, as `tools/TestRound` does. Then there is no such host, and the step's raw output keeps the whole error output.
- **likely home:** `csharp-rules-2`, after it has merged main, which changed the same files.
- **owner:** the lane of `csharp-rules-2`.
- **status:** open.

### "Your machine is kept." can come up to ten seconds too early (PLAY-KEEP, 31 December 2026)

- **source:** the third review pass of `PLAY-KEEP`.
- **summary:** if the connection to the machine is lost while a write is under way, the page says "Reload the page. Your machine is kept." before the browser has answered. If that write then fails, the page corrects its words, but a player who reloaded at once has lost the last change.
- **evidence:** seen in the reviewer's native play and read from the code: `Workshop.LostByReload` counts a machine whose write has not ended as kept, and a write counts as failed after 10 seconds. It needs two faults within that time.
- **likely home:** the next slice that changes what the page says when the connection is lost.
- **status:** open.

### Writes that were given up can push out older kept machines (PLAY-KEEP, 1 January 2027)

- **source:** the second review pass of `PLAY-KEEP`, and its random play.
- **summary:** the page gives a write up after ten seconds and writes the machine again at the next change. If the browser still carries the first write out, the machine has two entries among the twenty of its level, and enough of them push the older kept machines out. Saves of the player are not affected.
- **evidence:** in the reviewer's play 24 such writes pushed out all ten older kept machines. It needs a browser that takes more than ten seconds again and again.
- **likely home:** the next slice that changes `MachineKeeper` or the browser's store.
- **status:** open.

### A Delete in one tab does not know the bench of another (PLAY-KEEP, 1 January 2027)

- **source:** the first two review passes of `PLAY-KEEP`.
- **summary:** the list leaves out the machine on its own tab's bench only. A Delete there can take the kept entry of the machine that stands on another tab's bench. That tab writes it again at its next change; until then a reload does not bring it, and if the connection to the machine is lost, the tab says "Your machine is kept." although it is not.
- **evidence:** read from the code: `MachineKeeper.IsOnBench` and `Workshop.LostByReload` know one tab.
- **likely home:** the next slice that changes what the tabs know of each other.
- **status:** open.

### Two settings of belt parts still have a developer's name (PLAY-KEEP, 31 December 2026)

- **source:** the small words of `PLAY-KEEP`, which gave the other settings plain names.
- **summary:** the Conveyor belt's "Belt per turn" and the Wound spring's "Winding per turn" do not say what they do for the machine. "Belt speed" and "Winding speed" would.
- **why not now:** another lane holds the rope, pulley and belt packages.
- **likely home:** that lane's next slice.
- **status:** open.

### Some solves of a large heap stop before they have an answer (large piles, 31 December 2026)

- **source:** the implementer's runs of ENGINE-LARGE-ISLAND; its [contract](spec-engine-large-island.md) has the figures.
- **summary:** in a heap, some exact solves come back to a contact choice they had before and end by the stop rule. The bodies then sink into each other a little for a step. Each such solve also takes many factorisations.
- **evidence:** 120 balls, 30 s, about 56,000 solves a start: 34, 0, 393 and 27 stop, against 64, 47, 107 and 35 with the solver before the slice. The bodies are left approaching at 0.0002 m/s in the middle case and 0.11 m/s in the worst, 0.23 mm in a substep. The pile of 256, 3 s: 0 and 1, against 0 and 54.
- **the third start:** about 300 of its 393 come in seconds 16 to 18, in one group of 367 rows. The worst tick there takes 15.4 G instructions, where the old solver has at most 1.3 in those seconds, and 45 in second 22. No ball moves faster than 2.4 mm/s meanwhile. Why this group stops so often was not examined.
- **what it could need:** the reason why a choice repeats in `f32`, found on one of these solves. A smaller limit on the work would also cut solves that finish today; the contract says what that costs.
- **owner:** ENGINE-LARGE-ISLAND, in its next slices.
- **status:** open.

<a id="ball-keeps-spinning"></a>

### One ball of a heap keeps spinning on the spot (large piles, 31 December 2026)

- **source:** the implementer's 30 s runs of 120 balls in ENGINE-LARGE-ISLAND.
- **summary:** in a heap that lies still, single balls go on turning, so the heap does not fall asleep.
- **evidence:** the fastest spin after 30 s, from four starts: 0.0002, 0.69, 0.07 and 0.34 rad/s; with the solver before the slice 0.002, 0.55, 0.23 and 0.05. The fastest ball then moves at no more than 0.7 mm/s, and none of the 120 sleeps on either solver.
- **cost:** the spin does not feed it. It changes at most 0.001 rows a solve.
- **scene:** 120 balls poured into a heap. The second start gives 0.69 rad/s.
- **cause:** not examined.
- **owner:** unassigned.
- **status:** open.

### A row joins or leaves the exact solve on the kept factor (large piles, 31 December 2026)

- **source:** ENGINE-LARGE-ISLAND, whose [contract](spec-engine-large-island.md#what-comes-next) names it as the next slice.
- **summary:** the ascent makes a new factorisation at almost every change of its contacts. A correction for single rows on the factor it has would save about 0.3 to 0.4 of the 0.8 factorisations of a solve, by a first trial.
- **why it matters:** single ticks of a heap still take up to 15 G instructions, a halt that a player sees.
- **owner:** ENGINE-LARGE-ISLAND, as a slice of its own.
- **status:** open.

### A drum held twice, 50 µm off its axis, stops by itself (large piles, 31 December 2026)

- **source:** the implementer's scan for `TouchedDrumBeltTests` in ENGINE-LARGE-ISLAND.
- **summary:** a drum turns on a hinge while a fixed block touches its rim. When the drum's rim is 50 µm or more off its axis, the hinge and the block disagree by that much, and the solve brakes the drum far harder than its bearing does. Through the belt it brakes the ball that rides on it.
- **evidence:** the ball's extra slowing at 120 ticks per second, in halves of the gap that the test allows (1 is its limit). Up to 20 µm no value passes .73 on either tree.

| Ball | Main `9fb885f3`, 50 µm | This slice, 50 µm | Main, 100 µm | This slice, 100 µm |
|---|---|---|---|---|
| 0.05 kg | −53.2 | −53.2 | stopped at once | stopped at once |
| 1 kg | −138.7 | −138.7 | −221.1 | −221.1 |
| 5 kg | −308.8 | −308.2 | −767.9 | −768.1 |

- **older than the slice:** yes; main's own exact solve gives it. The test therefore ends at 20 µm and says so.
- **in the game:** not looked for in the lessons. A player can build it by standing a fixed part against a belt's drum.
- **cause:** not examined. The two holds ask for speeds that differ by the drum's spin times the offset, .25 mm/s at 5 rad/s and 50 µm.
- **owner:** unassigned.
- **status:** open.

<a id="rope-straight-row-jump"></a>

### A rope's length can jump past a straight row of wheels (ENGINE-ROPE-WHEEL-PLANE, 31 December 2026)

- **source:** the informed review of `5c696364`, and the implementer's walks in the closing repair.
- **summary:** when a rope leaves the wheels of a straight row and takes them up again, its length can change at once, in one plane. The player sees the load fall until the rope is tight, or sees it drawn in slowly. It needs both ends moving freely past the row, or wheels threaded in another order than they stand.
- **evidence:** wheels in order, both ends moving: 288 jumps in 21.6 million steps, up to .785 m with three wheels .9 to 1.2 m apart between the centres, at most .19 m from 1.6 m on; with one end fixed none. Wheels in another order: with one end fixed too, up to .83 m, and up to .27 m from 1.6 m on ([run log, E15](run-logs/spec-rope-wheel-plane.md)). These are calculated movements. It has not been seen in a Run.
- **cause:** for wheels in order, by reading, not shown: the rope has left both wheels, touches the second, and takes the first up again with an old turning sense, because two wheels off the rope never compare theirs. For wheels in another order it has not been examined.
- **likely home:** the next change to the rope's route, once a machine that a player can build shows it.
- **owner:** unassigned.
- **status:** open.

<a id="artwork-bounds-too-large"></a>

### A part's drawn size is measured too large when its meshes stand askew (element batch 3, 31 December 2026)

- **source:** the first run of the whole test project on element batch 3: `PalettePlacementTests.EveryPartCanBeStoodOnTheBench` and `EveryPartStandsWhereThePlayerPoints` failed for the Spiral tube.
- **summary:** `PlacementShadows.ArtworkBounds` (`ui/PlacementShadows.cs`) turns each mesh's own box into the world and takes the box around that turned box. For a round mesh that stands askew the result reaches past what is drawn, by up to 41% of the mesh's radius at 45°. A player can see it as a dashed outline larger than the part, and as turning rings further out than needed. `Workshop.HasFallen` also reads it, so a part can count as fallen a little late.
- **evidence:** the Spiral tube's lowest collar touches the bench, yet its box reached 0.13 m below it. The lowest chord of its coil has a radius of 0.7 m and leans 21°. Measured by the test, and the same by calculation from the scene.
- **what was done here:** the seven lowest chords were rolled about their own axis by four of their 64 sides, which changes neither the picture nor the solid. Other parts were not examined.
- **next idea:** measure the drawn corners of each mesh once and keep them, and take the world box of those.
- **likely home:** the next slice that changes the shared presentation or the part handles.
- **owner:** unassigned.
- **status:** open.

<a id="build-page-observations-batch-3"></a>

### Three things the build page makes harder than needed (element batch 3, 31 December 2026)

- **source:** the page check of element batch 3 in Chrome, with mouse and keyboard, in the 3D view.
- **summary:** (1) With the pointer near the left side, the message beside it is partly covered by the parts list. (2) The rings that turn a part overlap where a big part stands behind a small one, so a drag can take a ring of the wrong axis. (3) With Power, Signal, Rope or Belt in hand, a press within 24 units of a mark takes that mark. On a part with several sockets, a press on its middle can therefore join one of them without asking which.
- **evidence:** (2) a 1.4 m Ramp in front of the Spiral tube tilted sideways instead of downhill, and its ball never entered the tube. (3) a press on the Pool cue's middle joined Strike without asking; since its sockets were moved apart, only a press on the very middle still takes a mark, Draw back's.
- **ways round it today:** turn a part in the open and move it in with the arrows; press the socket itself.
- **destination:** the playability lane.
- **owner:** unassigned.
- **status:** open.

<a id="drive-blocked-through-a-joined-body"></a>

### A drive does not notice that a load holds it when the load touches a joined body (element batch 3, 31 December 2026)

- **source:** the review of element batch 3, finding F7, on the Powered and the Alternating diverter.
- **summary:** a supplied slider counts as blocked only while something presses on its own body. In both diverters the driven bar turns the blade through a gear, and a ball presses on the blade. The bar then stands still under full push, but its state stays "moving", so the lamp stays blue and does not turn gold. Any part whose drive works through a joint or a gear does the same.
- **evidence:** `ServoCommands.Observe` looks for a contact that pushes on the slider's own axis. Four dammed Cannonballs stop the Powered diverter's blade at 7° (`DiverterPoweredTests.AFullLaneStopsTheBladeUntilItClears`), and no contact is on the bar. The Docking ferry, which is not delivered (branch `ferry-later`), would be a third case: its gate is hinged to the deck that the motor drives. A Wall that ends less than about 0.30 m above the bench stops the empty deck by its gate, and the lamp stays cyan.
- **way round it today:** both diverters' descriptions say that the lamp stays blue while the motor pushes against a ball.
- **next idea:** call a drive blocked when it is commanded, pushes at its limit and does not move, whatever holds it. One rule for every supplied slider, in place of the contact on its own body.
- **likely home:** an engine slice of its own, or the next one that changes supplied drives.
- **owner:** unassigned.
- **status:** open.

<a id="held-drive-on-a-shared-battery"></a>

### A drive that is held loses its force on a shared Battery (element batch 4, 1 January 2027)

- **source:** the third review of element batch 4, finding B1, on the Docking ferry.
- **summary:** a drive asks for its rated power in every tick, also while it stands, and parts on one Battery share the power in proportion. The push is the granted power divided by the speed that the drive is *told* to have, so a drive that a load holds still gets a fraction of its force. A real motor has its full force at a standstill.
- **evidence:** with the ferry and a Docking lift on one Battery of 120 W, no rating of the ferry served both. The table is in section 6 of EL-062 on branch `ferry-later` (`17a58a95`).
- **way round it today:** a Battery for each part with a heavy load. The Docking lift's text says so.
- **waits on it:** [EL-062 Docking ferry](../../docs/planning/elements/EL-062-docking-ferry.md), unless it gets another gate.
- **likely home:** an engine slice on the power law of supplied drives.
- **owner:** the game's owner decides the law first.
- **status:** open.

<a id="rope-side-beside-opposite"></a>

### A rope changes sides through a wheel when an eye passes beside the opposite one (ENGINE-ROPE-WHEEL-PLANE, 31 December 2026)

- **source:** the live rope playtest after `27a56ab2` (its scenes looseOverWheel and edgeBalloon), and the implementer's search for the deeper cuts among eight wheels.
- **summary:** when the direction to one neighbour of a wheel passes close beside the one opposite the other neighbour, the wheel's plane turns over and takes the rope with it, through the wheel. A rope laid under a Pulley then carries its Weight over it. At the start of a Run a rope can be laid under the first Pulley of a row and run straight through the others.
- **evidence:** native runs. In looseOverWheel the straight line between the ends passes .056 m beside the wheel's centre, inside the wheel, and the rope goes from under to over it within about 6 ticks. In edgeBalloon it passes about .01 m beside the centre and the rope goes from over to under while it is tight. Laid at the start: .9% to 1.8% of random rows of two to eight Pulleys with a Hook and a Weight ([run log, E16](run-logs/spec-rope-wheel-plane.md)).
- **cause:** the contract's section 1 keeps the way and turns the plane, however close the two directions pass. It does not ask whether the line between the neighbours runs through the wheel or past its face.
- **tried and rejected (coordinator, 31 December 2026):** the rope keeps its side while the straight line between the two neighbours passes the axis between the wheel's two faces, with more than 120° between the legs. It then takes the other way, and its length changes at once. The Pulley's solid wheel, disc and rim, ends .205 m behind the groove and .015 m before it. The trial also laid the first rope without depth ([its own entry](#rope-first-lay)).

  | | on main | with the rule |
  |---|---|---|
  | other side depending on the step size, steps of 2 to 20 mm | up to 99% for a miss under 2 mm, up to 91% for 2 to 10 mm | 0% |
  | looseOverWheel | goes from under to over at .62 s | stays under, but the caught fall changes the speed by 9.2 m/s in one tick, not 5.6 |
  | edgeBalloon | under at 1.00 s, over at 2.21 s | changes only at 2.36 s; 1 mm at the start still decides whether it is then over or under |
  | the other scenes of 30 s (25) | | 23 the same; drawnUp and steep differ |
  | `RopeWheelPlaneTests`, the rule alone | pass | three tests of W2 fail |

- **why rejected:**
  - Two scenes that passed live change. In drawnUp the rope no longer goes under the wheel for a moment, and the ends are up to 8.26 m from where they were. In steep the Weight swings round behind the wheel and comes back through its thickness; the rope is then kept on the new side, slides off, and the Weight hangs straight from the Hook.
  - W2 no longer holds. The length jumps by 1.2 cm exactly through the opposite place and by 6 cm in a step of 1 cm where the rope leaves a twisted wheel, and a wheel that the rope has left still has a say (9.67 m, not 8.97 m).
  - The tug cannot be spread. At once, the length jumps by up to .46 m at the back face. Spread over the thickness, the sideways pull is 2.9 times the rope's own near the front face and 13 to 26 times near the back face (calculated, not run in the engine).
  - The threshold only moves: the front face is 1.5 cm before the groove, so a pass 1 cm further forward decides the outcome.
  - It needs a new declared field that joins a rope's port to its wheel's colliders, and a change of the wire format.
- **a later attempt must:** give the same side for every step size without a new place where millimetres decide; keep W2 and the live scenes, drawnUp and steep among them; pull no harder than the contract's section 3 allows; and not make the side depend on a wheel that the rope has left.
- **scratch files** (not in git, in the worktree `lane-rope-creep`, folder `.tools/rope/`): `side-tree/engine/gpu/RopeGeometry.Route.cs` (the trial; `ROPE_SIDE=0` gives main's rule), `side-tree/.tools/rope/side/Scenes.cs` with `side-run.sh` (scenes and test classes), `side-out/` (`scenes-faces.txt`, `scenes-faces-2.txt`, `little-faces.txt`, `tight.txt`, `steep.txt`), `blind-step/` with `out-faces.txt` (step size and tug), `side-tests-faces-only.log`.
- **live scenes, a rope tied level across its Pulley (1 January 2027, build marks 639343377227693321 and 639343404283419979):** the rope goes through the wheel in the first quarter second of the Run and the Weight drops to the bench. A player who ties a Hook, a Pulley and a Weight at one height meets it at once. In every scene the Hook is 2.4 m to one side of the Pulley, the Pulley at 3.4 m, a 4 kg Weight 1.5 m to the other side, the rope tight and its mark over the wheel. Heights are those of the parts' middles, below the Pulley's.

  | Hook lower by | Weight lower by | Does the rope hold? |
  |---|---|---|
  | 0 | 0 | no: over the wheel at .055 s, across its face at about .09 s, under it at .13 to .2 s, off it from about .24 s |
  | 0 | .25 m | no: under the wheel at .016 s, off it at about .16 s |
  | 0 | .5 m | no: under the wheel at .016 s, off it at about .12 s |
  | 0 | .6, .7, .8, .9 and 1 m | yes |
  | .25 m | .25 m | no |
  | .5 m | .5 m | yes |
  | 1 m | 1 m | yes |
  | 0, on the other side of the Pulley | 0 | no |
  | 0, tied from the Weight to the Hook | 0 | no |
  | 0, Pulley turned a quarter, all along the depth | 0 | no |
  | the same | 1 m | yes |

  Each scene was played once, for 5 to 6 s. The outcome does not follow from whether the straight line between the ends runs through the wheel: calculated with the Weight's eye .35 m above its middle and the Hook's eye at its middle (assumed, not measured), the rope still fails when that line passes .09 m below the wheel's centre and holds at .15 m.
- **likely home:** none yet; the rule that was tried is not adopted. The part of the fault that shows at the start of a Run goes to [the first lay](#rope-first-lay).
- **owner:** the rope lane.
- **status:** open, deferred.

<a id="rope-first-lay"></a>

### The first lay of a Run puts some ropes on the wrong side of a wheel (ENGINE-ROPE-FIRST-LAY, 31 December 2026)

- **source:** the study of the [entry above](#rope-side-beside-opposite).
- **summary:** a rope is sometimes laid on the other side of a wheel than its mark, and then in some rows straight through the next wheels, only because its ends stand some centimetres before or behind the wheels' plane.
- **law:** at the start, choose the side and the way of every wheel as if all points had the same depth, by the rule of the contract's section 1. The lengths and planes then follow from the real places as today. Nothing changes during the Run.
- **evidence:** 20,000 random rows for each kind and each number of wheels (1 to 5 and 8), all wheels in one plane and all marks on top. "Wrong" is another side than the rope has when its ends stand in that plane too. The law starts from that lay, so its figure only counts what turns over when the ends then go to their real places.

  | place of the ends, seen from the groove | wrong side, today | wrong side, with the law | cut over .1 m, today | cut over .1 m, with the law |
  |---|---|---|---|---|
  | a Hook .06 m before, a Weight .12 m behind | 0 to 2.6% | 0 | 0 to 2.6% | 0 to .8%, at most .40 m |
  | two Hooks | 0 to 2.5% | 0 | 0 to 2.4% | 0 to 1.3%, at most .20 m |
  | both one step behind | 0 to 1.5% | 0 | 0 to 1.9% | 0 to 1.3%, at most .18 m |
  | three steps apart | .4 to 9.3% | 0 to .2% | 0 to 5.5% | 0 to 3.0%, at most .39 m |
  | a metre each way | 2.4 to 29.5% | 0 to 1.8% | 0 to 14.3% | 0 to 10.7%, at most .39 m |

- **what remains:** the cuts in the last column. In the rows looked at, the points lie almost on one level line, and the rope leaves the wheels. With ends a metre each way and some marks below, up to 5.3% stay on the wrong side (28% to 32% today with two or more wheels). With two wheels and ends far apart, a few cuts are new: .9% of the rows at three steps, not .2%, and .2% at a metre, not 0.
- **sentences to change in** [the contract](spec-rope-wheel-plane.md): section 1, "At the start the rope takes the way that touches the wheel"; and the known limit "a tight rope laid under a wheel and through the next ones", with its .9% to 1.8% and its .30 m.
- **open points:**
  - The law alone has not run in the 27 scenes. Together with the rejected rule, every scene started on the same sides as on main.
  - `ARopeThatHasLeftAWheelRunsAsIfTheWheelWereNotThere` (W2) fails with it: 8.97 m, not 7.73 m. Probably the ropes over two and over three wheels now start on different sides, so that the test's layout must change; that is not proved.
  - `ATightRopeOverTwistedWheelsIsDrawnOffItsLengthOnlyByTheTwist` (W11, three wheels) misses its limit by 1.7 mm: 10.75 cm, not 10.58 cm. The cause is not known. Find it before the limit is touched.
  - Rows whose wheels really stand at different depths have not been counted. Seen without depth, such a row may get a side that does not suit it.
- **scratch files** (as above): `side-tree/engine/gpu/RopeGeometry.Route.cs` (`FlatStart`, on with `ROPE_FLAT=1`; with `ROPE_SIDE=0` it is this law alone), `blind-first/` with `out-side.txt` (the count of the rows; its section "laid without the depth, then main's rule" is this law), `blind.sh`, `side-run.sh`, `side-tests-main-flat.log` (the two failures). `Play` in `Scenes.cs` sets both parts itself, so it needs a small change to run this law alone.
- **since the groove (1 January 2027):** the Pulley's groove also draws a rope that is laid a little askew back to its middle. The table above was not measured again with it.
- **since ROPE-LINED-UP (1 January 2027):** parts put down at one depth have their ties and grooves at one depth, so the first row of the table no longer arises by itself. On a wheel next to an end that falls, the side is the one on which the rope will lie once that end hangs. The rest stands.
- **likely home:** the slice ENGINE-ROPE-FIRST-LAY, with a fresh builder when a lane is free (coordinator, 31 December 2026).
- **owner:** the rope lane.
- **status:** open.

<a id="rope-off-the-side-from-beside-the-groove"></a>

### A Weight beside the groove takes the rope off the side (ROPE-LINED-UP, 1 January 2027)

- **source:** the implementer's measurement, [E8 and E10](run-logs/spec-rope-lined-up.md).
- **summary:** a Hook level with the wheel and a 1 kg Weight .1, .2 or .28 m beside the groove, level with the wheel, .3 or .9 m over it. With the groove three of the nine hold for 15 s: .1 m aside from level and .3 m high, and .2 m aside from level. In the other six the rope comes off and the Weight falls. Without a groove none held.
- **cause:** the falling Weight pulls the rope taut at an angle to the wheel, over the flank of the groove, and the rope slides off over the side.
- **accepted:** by the coordinator, 1 January 2027: a rope that is pulled sideways off a wheel is believable.
- **status:** open, no cure planned.

<a id="light-load-slips-off-the-wheel"></a>

### A light Weight that is drawn up to the wheel slips off it and takes the rope along (ROPE-LINED-UP, 1 January 2027)

- **source:** the implementer's measurement, [E9](run-logs/spec-rope-lined-up.md).
- **summary:** 1 against 3 kg, 1.2 m to each side: in 3 of 9 heights the rope is still over the wheel after 15 s, as many as on main, but not the same ones. It stays on from -.2, -.05 and +.6 m (height of the start against the wheel's axis). In the other six it comes off after:

  | Start | Off after |
  |---|---|
  | -.6 m | 3.0 s |
  | -.3 m | 8.8 s |
  | -.1 m | 14.1 s |
  | level | 11.4 s |
  | +.1 m | 11.5 s |
  | +.3 m | 13.7 s |

  On main the rope lies on the wheel for 245, 39 and 46 of 1801 reads (2.0, .3 and .4 s) from -.6, -.3 and -.1 m, by the informed reviewer's measurement, so these three are better than before.
- **cause, as seen:** not the first knock, in any of the six. Within 1.5 s the light Weight lies still against the wheel's upper left, its eye .44 to .47 m from the axis, and the heavy one swings below, from .6 m to the left of the wheel to 1.5 m to the right. Then the light one begins to slide, after 2.7 s from -.6 m and after 8.5 to 13.7 s from the others. From -.6 and +.3 m it goes forwards off the rim, from the other four out over the edge to the left. It falls past the wheel, and the rope goes with it. Until it slides the rope lies over the wheel.
- **not known:** why it lets go when it does. From -.6 m it slides on the heavy one's first long swing to the right, as that one comes to the end of it; from the other heights it holds through several such swings first.
- **status:** closed by [the groove](spec-rope-lined-up.md): all nine hold for 15 s, and the 16 lifts of 1 and 3 kg of the live list for 30 s ([E10](run-logs/spec-rope-lined-up.md)).

<a id="rope-off-after-a-hit"></a>

### A Weight that swings in from far out can take the rope off the wheel (ROPE-LINED-UP, 1 January 2027)

- **source:** the implementer's measurement, [E10](run-logs/spec-rope-lined-up.md).
- **summary:** a Weight of .5 to 8 kg starts 1.2 to 1.8 m out, level with the wheel, the Hook level too. Since [ENGINE-STRAND-LOSS](spec-strand-loss.md) (2 January 2027) 60 of 60 such machines keep the rope for 30 s in line, 59 with the Weight 2 cm aside and 60 with it 5 cm aside. The one that loses it is a Weight of 8 kg, 1.8 m out and 2 cm aside, after 8.5 s, and after 5.6 s without the friction; it was not traced. Before that slice it was 56, 51 and 52, and the others lost the rope after 5 to 28 s; without a groove 60, 0 and 0.
- **cause, as far as traced:** before the review's repair and with lower flanks it was 58, 53 and 55 ([E11](run-logs/spec-rope-lined-up.md)). In the two that were lost in line then the first sideways speed comes from a contact, not from the rope: .914 m/s from a hit on the Hook, the same as without a groove, and .022 m/s from touching both flanks at once with nearly equal impulses. How that grows until the rope is off, and the cases with the Weight aside, were not traced.
- **status:** a known limit, decided by the coordinator, 1 January 2027. The flanks stay solid, because what is seen is solid. The push from the two flanks has [an entry of its own](#two-equal-contacts-push-aside).

<a id="harness-past-the-end-of-a-run"></a>

### The test harness names the wrong fault when a test asks for a tick after the Run's end (ENGINE-STRAND-LOSS, 2 January 2027)

- **source:** a cost probe that asked for 13,200 ticks of a 30 s Run.
- **summary:** the harness ends with "The incumbent physical publication failed after the tick settled", which sounds like a fault of the engine. The engine is right: `WorkshopSimulation.AdvanceCore` refuses a tick after `RunTickLimit` with `WrongPhase`. `WorkshopIntegrationHarness.AdvanceOne` publishes that refusal as if it were a tick, and `ClassifyPhysicalPublication` does not know it.
- **evidence:** one Weight on a Hook. A Run of 30 s settles 3,600 ticks and refuses the next one; a Run of 120 s settles 13,200. The limit counts ticks of the Run's own length, so a busy machine does not reach it sooner.
- **observable in the game:** nothing, by reading. The worker's loop (`WorkshopTickLoop.Run`) asks for the limit before each tick and ends the Run there, and the last Step ends it too.
- **destination:** the next slice that changes the harness: let `Advance` say that the Run is over.
- **status:** open, tests only.

<a id="guide-on-a-moving-body-gets-no-pull"></a>

### A guide on a moving body gets no force or torque from its rope (ROPE-LINED-UP, 1 January 2027)

- **source:** the review of d45016b4, recorded as latent.
- **summary:** the rope's row pulls on its two ends only. A wheel on a body that can move would not be pulled by the rope that lies on it. Since 2 January 2027 such a wheel would get the force of the strand's friction, but still no tension.
- **observable today:** nothing. The body of every part with a guide port stands still.
- **design:** [Dynamic Guides](../../docs/design/constraints-drives-and-transmissions.md#rope-over-guides) asks for that pull.
- **destination:** the slice that gives the first moving body a guide port.
- **status:** latent.

<a id="two-equal-contacts-push-aside"></a>

### Two equal contacts, taken in turn, push a symmetric Weight sideways (ROPE-LINED-UP, 1 January 2027)

- **source:** the implementer's trace, [E10](run-logs/spec-rope-lined-up.md).
- **summary:** a 1 kg Weight that hangs exactly in the wheel's plane touches both flanks of the Pulley's groove in the same tick. The two impulses are .908 and .911 N·s, and it leaves with .022 m/s sideways, where a symmetric machine should give none.
- **cause:** suspected, not shown: the contact solver takes the two contacts one after the other.
- **how to see it:** Hook at -2.4 m and a 1 kg Weight at 1.5 m, both level with the Pulley; tick 111.
- **likely home:** the solver slice ENGINE-SOLVER-STALL, which the lane random-machines records.
- **status:** open.

<a id="rope-end-before-the-hub"></a>

### The rope's law is rough for an end inside the wheel's circle, in front of the hub (ROPE-LINED-UP, 2 January 2027)

- **source:** the blind review of 7dd37028, measured again in the game's code by the implementer, [E13](run-logs/spec-rope-lined-up.md). Places x, y, z in metres from the wheel's axis.
- **summary:** the law holds while both ends stand more than .44 m from the wheel's middle: in 1,980,848 random steps of 2 mm the greatest pull is 2.6 times the tension, and the length grows at once 3 times, by at most 9 mm. With an end nearer:
  - The length grows at once 122 times, in two of them by more than .3 m, at most .453 m.
  - Held end (-1.034, .801, -.124), eye near (.052, -.036, -.105): the pull is up to 4.8 on eight ways to that place. Held end (-.578, -.093, -1.771), eye (.019, .009, .178): 12.9 if the rope is laid there, at most 1.8 on eight ways to it.
  - Held end (.545, -.235, .067), eye led towards (.299, -.193, .045): on one of eight ways the rope is off the wheel, and there the pull differs from the change of the length by up to 2.1 and the length grows by 5.7 cm at once.
  - Held end (-.477, 1.053, -.211), eye (.092, .118, .168): the length grows by 11 cm in a step of 2 mm.
- **cause of the jumps:** the rope leaves the groove because the turning that is left does not reach round, without counting what the end inside the circle takes of it. Over the flank it is then laid on the circle of .44 m, where it does lie on, and is taken up again, longer. Two repairs were tried and dropped, because each made the random steps worse ([E13](run-logs/spec-rope-lined-up.md)).
- **what a player sees:** 52 machines were played for 30 s each, with Weights before the hub, beside it and drawn up to it. No Weight is thrown and no swing grows. The game refuses a Weight whose eye stands right at the hub. One Weight is [moved at once](#weight-moved-at-once-in-a-jam); there the law is smooth.
- **status:** a known limit, decided by the coordinator, 2 January 2027.

<a id="rope-laid-over-the-flank"></a>

### A rope laid askew and more than half round starts over the flank, where a led one lies in the groove (ROPE-LINED-UP, 2 January 2027)

- **source:** the implementer, while repairing the blind review of 7dd37028, [E13](run-logs/spec-rope-lined-up.md).
- **summary:** the same two ends give two answers. A rope that goes more than half round and whose ends' plane stands more than 11.5° off the wheel is laid over the flank. Led to the same place from in line, it stays in the groove. In nine placements the two differ from .1 to .3 m aside on. Example, the ends (-1.1, -.3, 0) and (1.1, -.3, .2) from the wheel's axis: laid 2.714 m, in the groove 2.653 m.
- **what a player sees:** a Weight that hangs from the wheel's rim, its Rope anchor 2.2 m to the other side: up to .4 m in front of the wheel it hangs still. With the anchor .6 m in front the Weight swings 21 to 23 cm in depth, and 43 to 58 cm with it 2 m in front. The rope stays on the wheel for 30 s in all 20 machines played.
- **tried and taken back:** starting such a rope in the groove. Then the Weights above hang still, within 3 mm and 1.1 cm, and laid and led agree, save for one end .3 m under the axle and 1 m or more aside. But of the 60 machines with a turned Pulley one is lost: Hook (-2.4, 0), 4 kg Weight at (.6, -1.5), the Pulley turned by 46°: the rope comes off after 22.7 s and holds for 30 s with the present start. Two accepted tests state the present start, `RopeStartTests.AWeightSwingsToOppositeAnAnchorInFrontOfTheWheel` and `RopeSectionTests.AnEndBeforeTheWheelDrawsTheRopeOverTheFlankOnlyFromFarOut`.
- **decision:** the coordinator, 2 January 2027: start in the groove only if no series gets worse. One did, so the start stays as it was.
- **status:** a known limit, open. Whoever takes it up finds out first why that one machine loses its rope.

<a id="weight-moved-at-once-in-a-jam"></a>

### A Weight that is jammed between its rope and the wheel can be moved 12 cm in one tick (ROPE-LINED-UP, 2 January 2027)

- **source:** the implementer's play, [E13](run-logs/spec-rope-lined-up.md); 1 of 52 machines.
- **summary:** the eye goes from y = .096 to .217 m in tick 10, while the Weight's speed stays under .1 m/s. That is 1.5 J of height. Then the Weight falls, comes off the wheel and swings below.
- **how to see it:** Rope anchor at (-.8, -.3, .5), a 1 kg Weight with its eye at (.2, .1, .28), the places x, y, z measured from the Pulley's axis. The Pulley stands upright at (0, 0, 0), 6 m over the bench's surface. The rope runs anchor, Pulley, Weight and is as short as fits. The eye moves from (.2346, .0957, .2917) after tick 9 to (.2358, .2167, .2932) after tick 10.
- **cause:** not the rope's length: worked out on these ticks it is smooth, and the rope is only 2 mm too long, 1.184 against 1.182 m. Without the rope the same Weight is not lifted. A reading, not shown: the rope pulls the Weight almost straight against the contact with the wheel, and the correction of the places for both together slides it far along them.
- **before:** the same in 2afdb9f7. Not looked for on main.
- **destination:** the solver slice ENGINE-ROPE-CONTACT-SNAP.
- **status:** open.

<a id="rope-through-the-rim-of-a-cheek"></a>

### A rope that swings sideways passes through the rim of the Pulley's cheek (ROPE-LINED-UP, 2 January 2027)

- **source:** the film of 7a6055c0, [E13](run-logs/spec-rope-lined-up.md): a 4 kg and a 3 kg Weight over one Pulley, the lighter .3 m nearer to the player.
- **summary:** a span that leaves the wheel goes straight to its tie. When it swings sideways, it passes through the rim of a cheek instead of bending over it.
- **what a player sees:** a notch of about 4 pixels in the rim, at 1440 by 900, 3.5 to 3.9 s into the clip, on the first swing towards the player after the heavier Weight lands. The smaller swings after it do not show it. The rope on the wheel stays in the groove.
- **cause:** the groove's law places only the part of the rope that lies on the wheel. Nothing holds a free span off the rim.
- **destination:** the solver slice ENGINE-ROPE-CONTACT-SNAP.
- **status:** a known limit, decided by the coordinator, 2 January 2027.

<a id="rope-way-jumps-above-the-wheel"></a>

### The drawn rope jumps when an end is dragged sideways above the wheel (ROPE-LINED-UP, 1 January 2027)

- **source:** the implementer's measurement, [E9](run-logs/spec-rope-lined-up.md).
- **summary:** the rope changes at once between lying over the wheel and going the long way round it, and the length shown changes with it. A step of 2 mm makes up to 3.5 m.
- **where, at the wheel's own depth:** with the wheel's radius of .4 m and the other end to the left of it:
  - A Weight that is dragged .5 m or more above the axis: as it passes over the middle of the wheel. Up to .41 m above the axis there is no jump.
  - A Hook against a Weight, from .2 to .3 m above the axis on: as it passes over the wheel's left side and its right side (.34 to .49 m from the middle, farther out on the right the higher it is), and from .5 m on once more within .08 m of the middle. Between the two sides the rope hangs down the side of the wheel on which the Hook stands.
  - A Hook that is dragged straight up beside the wheel can cross the boundary at the wheel's side too, because it moves outwards with height: with a Weight at (3, -.05, 0), a Hook at x = -.5 jumps by 1.99 m at y = 2.94 (places x, y, z in metres from the wheel's axis).
  - A Weight does not jump when it is dragged up or down beside the wheel, or sideways under it.
- **where, at another depth:** there the rope jumps on an up or down drag as well, and on a sideways drag under the wheel. Measured by the blind reviewer with the dragged end 1.3 m in front of the wheel:
  - Hook (-2.4, 0, 0), Weight dragged up past y = .02: .85 m at x = 1, 1.19 m at x = .5, 1.69 m at x = 0. Main has no jump there.
  - Weight (3, -.05, 0), Hook at x = -.5 dragged up past y = .17: 1.23 m.
  - Weight (-1.2, .8, 0), another Weight dragged sideways at y = -1 past x = .56: .82 m.
- **cause:** while both ends are on one side, the rope goes round the wheel, as it will once the falling end hangs; with an end on each side it passes over the wheel. An end led once round the wheel must meet such a place under any rule (reasoned). On main the jumps are fewer and smaller, up to .8 m in the same drags, but the rope is then laid past the wheel in machines that should hang over it.
- **effect on a Run:** none: the bench draws the way with which the Run begins.
- **status:** open, accepted by the coordinator; no cure planned.

<a id="rope-sag-sideways"></a>

### A loose rope bulges sideways where it hangs almost straight down (ENGINE-ROPE-WHEEL-PLANE, 31 December 2026)

- **source:** the blind review of `ceccb4ee`, point 2. The fault is older than that slice.
- **summary:** the page draws the sag of a piece square to it. A loose piece between a rim and a Weight close below it stands out to one side, and turns over to the other at once when the Weight passes below the rim.
- **evidence:** with .6 m of slack the bulge on one side changes by .32 m while the Weight moves 2 cm. In the random movements of [run log, E17](run-logs/spec-rope-wheel-plane.md) the picture jumps in 92% to 100% of the machines with one or two wheels.
- **cause:** `RopeGeometry.Sag` takes the direction down, square to the piece. For a vertical piece there is none.
- **tried:** the sag straight down, with the place where a piece first meets a wheel worked out for it. The jumps below a wheel go, but where an end stands above its wheel the arcs no longer fit: the deepest cuts double, to .21 to .29 m, and jumps of up to 1.9 m remain. So the length of the arcs (`Steeper`) must change with it, and a choice is needed of the side on which a loop beside a wheel falls.
- **idea for the slice (reasoned, not calculated):** draw a loose piece as a real hanging curve of its given length, in the upright plane through its two ends.
  - **Why nothing turns over:** there is one such curve for each length. As one end passes above the other, the curve narrows to a loop below the lower end and opens again on the other side. The plane is undefined there, but the loop has no width.
  - **On a wheel:** a wheel that the curve meets divides it, as now, and the arc goes on until the curve leaves the rim along it.
  - **One shared horizontal tension:** the first touch is smooth only if the divided curve is the undivided one at that moment. So all pieces of a rope share one horizontal tension. That replaces today's sharing of the slack by the cube of the lengths.
  - **What would still jump:** an end that stands above its own wheel, the 1.9 m case. The loop must hang down on one side of the wheel. When its lowest part passes the wheel's centre line, it changes sides, and the arc changes by up to half a turn. The curve cannot remove that choice; the side would have to be remembered.
  - **What stays:** a loose rope still clings to the underside of a wheel, unless its arc may loosen too.
- **status:** closed by [ENGINE-ROPE-SAG](spec-rope-sag.md) with that curve. One part stays open, with an entry of its own: [an end above its own wheel](#rope-end-above-wheel).

<a id="rope-end-above-wheel"></a>

### A loose rope changes sides at once when its end passes over its own wheel (ENGINE-ROPE-SAG, 31 December 2026)

- **source:** ENGINE-ROPE-SAG, known when it was planned.
- **summary:** an end that stands above or inside the wheel that its rope lies on last gives a nearly upright piece that stands on the rim below the end. Its loop hangs down into the wheel, deeper the farther the end stands in over it. In some machines the loop changes sides at once instead, when the end passes over the edge of the rim, not over the middle.
- **evidence:** [the measurement](spec-rope-sag.md#measured). A cut of more than 3 cm in 92,378 of 996,018 pictures with an end above its wheel, against 70,691 of 1,043,931 on main; for a rope that carries one wheel in 221,507 of 992,916 against 3,495 of 1,082,377, and up to the full .4 m against .114 m. Jumps in 71 of the 1,560 machines of the first set, up to 1.11 m; in the second set up to 2.46 m. A few machines jump farther than on main, most of them where the law takes the rope on to a wheel or off it: 633 of 200,000.
- **cause:** the loop has to hang on one side. Nothing remembers which, so it follows the place of the end. A piece also cannot rest on the wheel at which it ends and hang down beside it.
- **the same place in the code, also open:** both ends exactly on the rim of one wheel leave no piece in which the slack can hang, so 3.26 m of rope is drawn 1.26 m long. An end inside a neighbouring wheel is drawn straight out of it.
- **idea (not calculated):** let a piece rest on its own wheel as it does on one that it passes, and keep the side as running state until the loop would slide over by itself.
- **likely home:** none yet; a Weight seldom stands above its own Pulley with a loose rope.
- **owner:** the rope lane.
- **status:** open, deferred.

<a id="idle-parts-keep-their-share"></a>

### Idle powered parts keep a share of the Battery that nobody gets back (element batch 5, 1 January 2027)

- **source:** the first review of element batch 5, finding F4.
- **summary:** a part that has power but does little or no work still takes its full share of a common Battery. The other parts on that Battery get less than they need, although the Battery has power left.
- **evidence, by arithmetic from the drive request:** a default Motor asks for 400 W, also when nothing resists it. A default Airlift on the same 120 W Battery asks for 80 W, gets 20 W and does not lift a Basketball. The ferry and the lift of element batch 4 are the other case: [a held drive on a shared Battery](#held-drive-on-a-shared-battery).
- **cause:** a drive asks for its rated power in every tick while it is enabled ([drive request](../../docs/design/multi-domain-simulation.md#drive-request)), and the grants are shared in proportion to the requests. What a part does not use stays in the Battery and is not offered to the others in that tick.
- **until then:** the descriptions of the Airlift and the Electric mixer tell the player to give them a Battery of their own.
- **likely home:** the drive law that waits for the owner.
- **owner:** the owner, for the law; the engine lane, for the work.
- **status:** open.

<a id="rope-through-a-wheel-passed"></a>

### A tight rope runs through a wheel that it passes between two others (ROPE-LINED-UP, 1 January 2027)

- **source:** the implementer's measurement, scenes orderThree and orderFour.
- **summary:** a player who lays a rope over three wheels in another order than they stand (first the left, then the right, then the middle one) sees its straight piece from left to right go through the middle wheel, by up to .09 m, the half of its thickness.
- **older than the slice:** yes. A straight piece meets only the two wheels at its ends. Before, groove and rope stood .12 m in front, so the piece passed before the wheel's face and cut the rim alone (.02 to .03 m). Now it lies in the wheel's middle plane.
- **effect on the machine:** none measured; the loads end at the same places on the same sides.
- **cure:** a rope that rests on a wheel it was not laid over, which is a new general capability.
- **owner:** unassigned.
- **status:** open.

<a id="ownership-oracles-do-not-run"></a>

### `Ownership --oracles .` does not get as far as its policy check (unused C#, 1 January 2027)

- **source:** the implementer's three runs of the tool on the slice's tree.
- **summary:** the run ends with "Actual policy capture has binding errors" in `OwnershipOracles.CheckCurrentPolicyAsync`: the compilations that the tool puts together itself have compile errors, although the real builds have none. It stops before it reads one policy entry, so the entry this slice removed is not the cause. The exception is unhandled, and it does not list the errors; `--members .` does.
- **what it needs first, and its README does not say:** a Release build of `CuriousContraptions.tests` with `PlaytestDiagnostics=true`. Without a Release build its first compilation lacks a reference; a Release build without that property does not compile the tests.
- **cause:** two older changes, and not the unused C# slice. The tool drops the `using` aliases of the project files (CS0138, since c36abf99, 5 November 2026). Behind that, `WorkshopSimulation._operation` lies outside the projects it captures (since 71135ecd, 30 October 2026).
- **who uses it:** no hook, workflow or script runs the program. `tools/Coverage` uses its library for the declared owners (`CurrentOwnerMembership`), and that part works and is tested.
- **cure:** the source capture, its oracles and its policy are deleted, and the reading of owners stays ([record](spec-ownership-tool.md)).
- **status:** resolved, 2 January 2027, by the slice `ownership-tool`.

<a id="shared-compiler-wrote-broken-programs"></a>

### A shared compiler server wrote broken programs (the quick commit check, 1 January 2027)

- **source:** five commit checks of several lanes that failed between 21:14 and 21:17, their logs, and the crash reports of macOS.
- **summary:** the C# compiler server that all worktrees shared wrote programs that .NET could not load (`TypeLoadException`, exit code 134). The builds then reported up to 2,692 errors about missing types. The same sources gave working, identical programs without a server and with a new server of its own.
- **cause:** unknown, and no attempt was made to repeat the fault, because every lane waited for this slice. What is known: at 21:11 a second server started on the same pipe name as the first, with another `TMPDIR`. The `TMPDIR` of the first, a folder of a test round, had been deleted by then. No fault of this kind is known from before 21:11. That is timing, not proof.
- **effect:** none on a build of this repository since this slice: `Directory.Build.props` gives no build the shared server, and the commit check has a server of its own. A lane has this once it has merged the slice. A project outside the repository's folders, such as one that a test writes, still may use the shared server; `tools/TestRound` switches it off for those.
- **next step:** on a pipe name of its own, delete the `TMPDIR` of a running server, start a second server on the same name, and compare the programs with those of a build without a server.
- **to win the time back:** an incremental build takes 7 to 36 s longer without a server ([measured](spec-quick-commit-check.md)). A server for each worktree, named through `SharedCompilationId`, can be tried when the cause is known, or what such servers cost in memory: the one of a commit check took up to 2.9 GB.
- **owner:** unassigned.
- **status:** open.

<a id="godot-exporter-crash"></a>

### Godot's exporter and importer sometimes crash (first seen in the commit hook's web build, 1 January 2027)

- **source:** the first attempt to commit `ae889124`, 23:16:51, about 14 s after the exporter started, load average about 80.
- **summary:** the step that packs the web game (`2dog.import --export-pack Web`) ended with code 139, so the hook refused the commit. The same staged files passed at the second attempt.
- **evidence:** `EXC_BAD_ACCESS` at address 0x0 on a thread of Godot's own: `libgodot-editor.dylib+30017404`, called from `+21491420`. Report: `dotnet-2027-01-01-231653.ips` in `~/Library/Logs/DiagnosticReports`.
- **not the known crash:** that one was on .NET's finalizer thread, in `libgodot-debug.dylib`.
- **again:** 2 January 2027, 00:32:36, load about 64, in the commit check of a change to documents only. Again code 139 and address 0x0, but at `libgodot-editor.dylib+70557628`, called from `+75743632` (`dotnet-2027-01-02-003242.ips`). The same files passed at the next attempt. A third report in the same library, `dotnet-2027-01-01-234553.ips` (`+14274932`, `+70280284`), is of an export in `lane-test-runner`.
- **the import crashes too:** 2 January 2027, 02:34:09, in the commit check of a merge in `lane-random-machines`. Code 139 came from `TwoDogImportGodotProject` in the solution build: the same program on the same library, but it imports the files and exports nothing. Report: `dotnet-2027-01-02-023410.ips` (`+7437848`, called from `+70200836`). The three reports above are all exports.
- **the import again:** 2 January 2027, 06:06:54, load about 27, in the commit check of the merge of `2390e466` into `play-strands`. Code 139 from `TwoDogImportGodotProject`, address 0x10 on Godot's "WorkerThread 6": `libgodot-editor.dylib+3191228`, called from `+70200896`, close to the caller of 02:34. Report: `dotnet-2027-01-02-060654.ips`. The same merge had been built without an error a few minutes before.
- **cause:** not known. The offsets differ each time, and neither commit changed a scene, asset or C# of the game.
- **what still can crash:** the commit check runs neither ([record](spec-commit-check-3.md)). The full round runs no export ([record](spec-commit-check-2.md)) but still imports, so a crash there can still end a sound round. Its tests need the import: every class of `CuriousContraptions.tests` first starts the Workshop, which loads imported icons. The pack check of `publish-slice` and GitHub run both.
- **if it comes again:** compare the offsets first.
- **owner:** unassigned.
- **status:** open for the cause.

<a id="gate-test-host-abort"></a>

### The host of `dotnet test` aborted after every gate test had passed (2 January 2027)

- **source:** the commit check of `lane-random-machines`, 04:31:54. The same staged files passed at the second attempt.
- **summary:** all 192 gate tests had passed and the result was printed. Then the run ended with "Test host process crashed" and exit code 1, so the hook refused the commit.
- **evidence:** signal `SIGABRT`: a .NET exception that nothing caught, on a pool thread. Report: `dotnet-2027-01-02-043155.ips` in `~/Library/Logs/DiagnosticReports`. The exception's name is not known: `dotnet test` passes on only the beginning of the host's error output, and there an ordinary message of the Workshop's start fills it.
- **which process:** the test runner's own host, not the one that runs the tests. `dotnet test` starts `testhost.dll` in a process named `dotnet`, and that starts the test program in a process with the name of its project, which alone holds the Workshop and Godot. Seen in the process list of a run of `tools/CodeGate.Tests`; the report names `dotnet`.
- **what follows:** neither the Workshop's start nor Godot's shutdown ran in the process that aborted, so `tools/CodeGate.Tests` ([record](spec-commit-check-3.md)) alone did not remove this. The commit check now starts the test program itself, so that host no longer runs in it.
- **not the same as** the [crashes of Godot](#godot-exporter-crash) or the two crashes of the full suite in October 2026: those ended with code 139.
- **cause:** not known, and not looked for further: nothing in the repository starts `dotnet test` any more.
- **if the program itself ever ends like this:** the check is refused, its report names the exception, and the raw file holds the whole output.
- **owner:** unassigned.
- **status:** closed for the commit check by [commit-check-3](spec-commit-check-3.md), without a known cause.

<a id="string-name-release-crash"></a>

### The binding's release of a `StringName` ended the test program once (1 January 2027)

- **source:** a run of `CuriousContraptions.tests`, 1 January 2027, 17:23:38, code 139. Found again while [godot-owner](spec-godot-owner.md) repaired the two other crashes of that kind.
- **summary:** the finalizer thread of .NET released a `StringName`, and Godot's `StringName::unref` read address 0x4. Nothing in the game's own code stood on that thread.
- **evidence:** `CuriousContraptions.tests-2027-01-01-172339.ips` in `~/.claude/plans/tim-evidence/crash-139/`: thread 6, `libgodot-debug.dylib+46290180`, called from `FinalizerThread::FinalizeAllObjects`.
- **not the same as** the crashes of 1 January, 14:57, and 2 January, 12:59: there a resource was freed while Godot was being given it. The rule of godot-owner does not cover this one.
- **cause:** not known. Two gaps are seen by reading the pinned version (2dog 4.7.2.91). `StringName.Dispose` passes Godot a raw pointer into an object that the collector may move. And it releases the name before it takes the object off the list that the engine's shutdown also releases. Later versions of 2dog, also of the 4.7 line, closed the second gap in September 2026; the first is still in them.
- **tried:** a program of its own with this binding made names and let them go, also with a second thread that made the collector move objects: 608,894 names, 113,540 collections, no crash.
- **what would prove it:** the same program ending at this offset, and not ending there with one of the two gaps closed.
- **if it comes again:** compare the offset first, and keep the report.
- **likely repair:** a newer binding, as a slice of its own. 2dog fixed the cause of the two other crashes in its pull requests 129 and 130, first released in 4.8.0.241 on 15 December 2026. That upgrade is also worth a look for this crash, although no release is known to close the first gap.
- **owner:** unassigned.
- **status:** open for the cause.

<a id="arch-9a-row-count"></a>

### `arch-9a-catalogue` expects 22 rows in the parts list (1 January 2027)

- **source:** the review of `ae889124`; older than that slice.
- **summary:** `tools/e2e/arch-9a-catalogue.test.ts:117` expects 22 rows, and the bundle gives 78, so the suite fails when it is run. The row positions in that file (`LAST_UNSCROLLED_ROW`, `LAST_ROW_Y_SCROLLED`) are for the same 22 rows.
- **destination:** the browser phase, when the suite is switched on again.
- **owner:** unassigned.
- **status:** open.

<a id="two-small-words-of-the-line"></a>

### Two small faults of the status line (the break-it report on words and controls, 2 January 2027)

- **source:** the break-it agents of 2 January 2027.
- **summary:** with a part from the list in hand, `Delete` says "Choose a part or a connection first.", although a part is in hand. And the line that tells of the Menu stays after `Tab`.
- **evidence:** both seen in Chrome, the first twice, the second through 12 presses of `Tab`.
- **destination:** the next slice that changes the words of the line.
- **owner:** unassigned.
- **status:** open.

<a id="run-number-takes-limit-silently"></a>

### A number that takes its limit in a Run would not say so (the words about a number, 2 January 2027)

- **source:** the playtest of `e0e4c549`, from reading.
- **summary:** `AskScalar` in `ui/WorkshopConfiguration.cs` takes the limit for a setting that is declared so, and the line then says only that it changed. [Player experience](../../docs/design/player-experience.md), section 10, item 10 wants the limit named.
- **evidence:** no player can meet it. The two numbers that a Run offers, the speed of the Electric motor and of the Mixer, are refused beyond their limits.
- **destination:** the slice that first declares a number for a Run that takes its limit.
- **owner:** unassigned.
- **status:** open.

<a id="strand-not-named-again"></a>

### A strand is not named again after newer words until the pointer has left it (PLAY-STRANDS part 1, 2 January 2027)

- **source:** the Chrome check of `551f8903`.
- **summary:** when the page says something newer while the pointer is on a strand, the line does not name that strand again, however far the pointer moves along it, until the pointer has left it once. A player meets it when he pulls a part, presses `Escape` and moves along its rope, or presses Undo with the pointer on a rope. The band is drawn and a click chooses the strand all that time.
- **cause:** `ShowButtonWords` in `ui/WorkshopButtonWords.cs` takes a strand as newly reached only when it is another one than before.
- **repair and test:** about 3 lines, written down in the [contract](spec-play-strands.md#strand-named-again).
- **why not now:** the reviews of part 1 are at the hard stop (decision 24aq), and the mark and the click agree.
- **destination:** PLAY-STRANDS part 2, its first item.
- **owner:** the implementer of part 2.
- **status:** repaired in `7a877de1` and `dd82f9ec` on `connect-easily`, not published yet.

<a id="rope-lessons-earlier-form"></a>

### Two rope lessons are still stored in the earlier form (PLAY-STRANDS part 2, 2 January 2027)

- **source:** acceptance row S11 of the [contract](spec-play-strands.md).
- **summary:** "A helping weight" (`counterweight`) and "The long way round" (`pulley_depth`) store the middle of each Weight, where a machine now has the place of its base. So the game cannot open them yet. `KnotTests.ARopeLessonLightsItsLampWithItsStoredAnswer` builds both machines itself, with the middles turned into bases.
- **what it takes:** write both again in the present form in `content/puzzles.json`, solve each through the player's own placement, and open them in the list. The test then reads the stored answers.
- **destination:** the slice that opens these lessons.
- **owner:** unassigned.
- **status:** open.

<a id="run-loop-without-owner"></a>

### The worker's run loop has no owner that can await it (csharp-quality-rules, 2 January 2027)

- **source:** the reviews of `cb3745f6` in [csharp-quality-rules](spec-csharp-quality-rules.md).
- **summary:** `CuriousContraptions.Simulation/Program.cs` drops the task of `RunLoop` in two places. The loop catches its own failure, so nothing is lost silently. What is missing is an owner that can await it, and that touches how the worker pauses, resets and ends.
- **evidence:** lines 191 and 195 of that file, `_ = RunLoop(RunTick.TakeOwnership())`.
- **cause:** the lint rule `no-dropped-task` goes by the name of the method, and this one does not end in `Async`.
- **repair:** an owner for the task. The C# gate, which knows types, refuses a discarded Task or ValueTask whatever the method is called, and replaces the lint rule. The two discards of `ContinueWith`, in `engine/gpu/BrowserWorkshopClient.cs` and `tools/E2eRunner/ChildProcess.cs`, get a form that the gate accepts. There is no list of exceptions.
- **destination:** commit 3 of that slice, the next one.
- **owner:** the implementer of that slice.
- **status:** open.

<a id="break-it-not-tried"></a>

### Break-it agents: not tried yet

A lasting entry, not a fault. The [agents that try to break the live game](../../docs/delivery-workflow.md#break-it) read it first and replace the list at the end. Last replaced: the part on machines on 1 January 2027, by the coordinator; the part on words and controls on 2 January 2027, from section 4 of that agent's report.

Machines:
- a running power loop;
- an endless stream of balls;
- a fast clock on the cue and the latch;
- extreme settings after Save and Load;
- solving a lesson;
- blocked storage.

Words and controls:
- Pause, Resume and Step, also in quick turns;
- the Difficulty slider and the Atmosphere list;
- View left and right, Zoom in and out, `Shift+Tab`;
- `Page Up`, `Page Down`, `W`, `A`, `S` and `D` while a number is typed;
- Save, Load or another lesson pressed while a number is typed;
- − held down to the lower limit;
- a Fan that runs on a belt, and its Width;
- whether the Battery's Supply, Capacity and Charge at start change what a powered part does;
- the settings of the Goals group (Basket, Pool pocket) and the Structure group (Wall, Ramp, Size grate);
- the settings of the Trampoline, Tennis ball, Balloon, Conveyor belt, Impact switch, Weight and Electric mixer in a Run;
- long part names (Alternating diverter, Exactly one gate) in the panel and the line at 1280 × 720;
- the words of ropes and belts with real ropes and belts, and Cut rope during a Run.
