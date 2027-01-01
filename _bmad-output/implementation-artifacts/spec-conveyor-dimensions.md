---
title: 'conveyor-dimensions: Length and Width change the whole Conveyor, through one list of geometry bindings'
type: 'feature'
created: '2027-01-01'
status: 'done'
baseline_revision: '1a60888eeedaf03611f0195339ecfba19b5065e9'
review_loop_iteration: 1
followup_review_recommended: true
context:
  - '{project-root}/AGENTS.md'
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/docs/planning/elements/CAT-019-conveyor.md'
  - '{project-root}/docs/design/element-packages-and-bundles.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
warnings: []
deferred:
  - 'Moving treads and the direction arrow (CAT-019 R3): deferred-work.md#conveyor-treads-and-arrow'
---

<intent-contract>

## Intent

**Problem:** the Conveyor shows Length (1 to 10 m) and Width (0.6 to 4 m), and neither changes anything: the belt stays 3 x 1.2 m. The package has no way to say that a setting moves a hinge, a link rim, a collider of a moving body, or a port along two axes.

**Approach:** replace the three separate parameter bindings (base collider, port position, snap socket) with one declared list, `GeometryBindings`: a parameter drives one component of one named target. The targets are a collider of any body, a hinge frame, a port, a link rim and a snap socket. Every reader asks that list. The Conveyor then declares its dimensions as data.

## Boundaries & Constraints

**Always:** one mechanism; no Conveyor name in the engine; all users of the three old bindings move in the same commit; the default size stays as it is; visible means solid; a value out of range is refused and changes nothing.

**Never:** a wire format or substep change; `engine/gpu/Rows`, the contact solver, friction, sleep, strand or rope files (except the one hinge argument in `engine/gpu/RopeSections.cs`, allowed by the coordinator), `elements/Domino`, `ui/WorkshopKeeping.cs`, `ui/WorkshopSaves.cs`; still treads; a fallback or an old-format reader.

**Out of scope (coordinator, 1 January 2027):** the moving treads and the direction arrow. They need a wrapping value mapping in the wire schema and the animation worker, and are a slice of their own.

**Acceptance.** Every row runs the real package through the production Run or bench.

| Row | Given, when, then | Control and boundaries |
| --- | --- | --- |
| D1 | Length 6 m, Width 2 m, a supplied Motor: a ball dropped at x 2.5, z 0.8 lands on the belt and is carried along +X | the same drop at the default size falls past the belt |
| D2 | At 1 and 10 m and at 0.6 and 4 m the roller, both ports and both rims sit at ±(Length/2 − 0.15) and Width/2 + 0.18 | the default size |
| D3 | A ball crosses the whole of a 10 m belt and falls off its end | it is still on the belt past where the default one ends |
| D4 | A Motor drives a resized Conveyor through its moved input. Motor and wheel have one kind of connection, drawn as a belt between the two rims | no link: the roller stays still |
| D5 | On the bench the drawn belt, rails, rollers, supports and wheels are the solid ones at both ends of each range, and a length drag moves the drawn roller at once | the default size |
| D6 | The roller's mass grows with its length as a solid cylinder's does | the default mass and moments |
| D7 | Reset, and Save then Load, keep the size: the same compiled geometry | a second machine at the default size |
| D8 | A Length or Width out of range or not finite is refused and leaves the machine as it was | the bounds themselves are accepted |
| R4a | Stalled belt: [CAT-019 section 5](../../docs/planning/elements/CAT-019-conveyor.md#5-acceptance-outline) | without the Wall the box travels |
| R4b | Underside contact: the same section | the upright belt carries the ball |
| G1 | The bundle refuses a binding whose target, component or parameter does not exist, that is stated twice, that resizes something that has no size, or whose default disagrees with the declared place | the valid declaration is admitted |
| G2 | A free part put down at a size other than its default rests on the surface at that size | the default size |
| G3 | A ball put down where a resized Conveyor's input wheel stands goes beside it, and the game takes it there | the default size, where that place is free |
| G4 | A part without a body may move its ports and sockets by a setting | a collider, hinge or rim binding on it is refused, typed |

</intent-contract>

## State

Complete: published as `e83b7724`, and the live playtest passed on 1 January 2027. Records: [run log](run-logs/conveyor-dimensions.md), with the terminal receipt at its end.

## Doubts settled

- **A new wire format is not needed.** The bindings are resolved at compile, so the worker receives the same records as before.
- **The rope start reads hinges too.** `RopeSections` poses moving bodies from the hinge frames. It gets the resolved hinges through its one argument (coordinator, 1 January 2027); nothing else in the rope files changes.
- **Refusing every setting that binds nothing** (the rest of `ENGINE-PARAMETER-BOUND-FRAMES`) stays with that story, as its own admission rule. A scan of the built bundle found no other part with a dead setting: the Conveyor's two were the only ones.
- **A resize moves only the bodies that the setting moves.** A body whose start does not depend on the changed setting keeps the pose its machine gave it, so a Springboard's pressed plate does not jump back during a drag.
- **Not bound here, because no part needs it yet:** slider frames, airflow origins, joint limits, store capacities and `Choice` value tables. They stay with the story.

## Code Map

- `CuriousContraptions.Abstractions/GeometryBindings.cs` (new): the target, the binding, and the one evaluation.
- `CuriousContraptions.Abstractions`: `SceneGeometry.cs`, `PortDescriptor.cs` and `BundleServices.cs` lose the three old bindings.
- `CuriousContraptions.Bundle`: evaluation for every body (`BundleGeometry.cs`), admission (`BundleValidator.cs`, `SnapSocketValidation.cs`), lookup (`RunControlBindings.cs`).
- `engine`: the readers of a declared place ask the list: `gpu/DeclaredPhysics.cs`, `gpu/ElementPortCatalogue.cs`, `gpu/MechanicalLinkCompiler.cs`, `gpu/WorkshopPhysicsCompiler.cs`, `gpu/RopeSections.cs`, `PlacementPutDown.cs`, `PlacementPose.cs`, `PartDefinition.cs`, `MachinePart.cs`.
- `elements`: thirteen packages state their bindings in the new form; the Conveyor gains its own.

### Capability probe

Checked at the baseline, before the first edit.

**Present, with an exercising test**

| Capability | Symbol | Exercised by |
| --- | --- | --- |
| A base collider's component follows one real parameter | `ColliderParameterBinding` (`CuriousContraptions.Abstractions/SceneGeometry.cs:27`), `BundleGeometry.Shapes` (`CuriousContraptions.Bundle/BundleGeometry.cs:33`) | `ParameterizedBodyIntegrationTests`, `VisibleSolidColliderTests` |
| A snap socket's offset follows one real parameter | `SocketParameterBinding` (`SceneGeometry.cs:69`) | `TubeMouthSnapTests` |
| Mass and moments as a polynomial of one parameter | `MassScalar`, `PrincipalMomentDeclaration` (`CuriousContraptions.Abstractions/MassFrameValues.cs`) | `ParameterizedMassTests`, `WeightTests` |
| Art node place and scale, and the resize handles, follow parameters | `PresentationParameterBinding`, `PresentationSizing` (`CuriousContraptions.Abstractions/ElementPresentation.cs`) | `WorkshopPipeLengthTests`, `WorkshopWallTests` |

**Present, untested:** none.

**Narrower**

| Capability | Gap |
| --- | --- |
| Port position | `PortPositionBinding` (`PortDescriptor.cs:69`) takes one parameter; the Conveyor's ports need two |
| A collider of a moving body | no binding names a body; `BundleServices.BodyColliders` reads the raw shapes |
| Bench pose of a moving body | `PartDefinition.DefaultBodyPoses` is fixed at the default settings |
| Resting pose of a free part | `PlacementPose.Rest` reads the colliders at the default size, so a resized ball or Weight is put down at the wrong height |

**Missing:** a hinge base frame and a link rim centre that follow a parameter; a presentation mapping that wraps a travel into a pitch (treads, out of scope); refusal of a setting that binds nothing (stays with the story).

**Direct consumers of the three old bindings:** thirteen packages with collider bindings (TennisBall, DockingLift, Ramp, BallDiverter, PipeLarge, Airlift, MovingCage, SizeGrate, Cradle, Pipe, Balloon, Wall, Weight), three of them with socket bindings too, one (Weight) with a port binding; the bundle's schema, validator and run-control lookup; the port catalogue; and their tests. All move in this slice.

**Open owner decisions:** none.

**Shape and tier:** one engine capability with the package that needs it. Shared engine, abstraction and bundle code changes, so it is engine tier: all six review layers, and one full round that the coordinator orders after review.

### Element-free record (the eight questions of `_bmad/custom/element-free-engine-design.md`)

| Question | Answer |
| --- | --- |
| What behaviour is delivered? | A declared setting can move or size any collider, hinge frame, port, link rim or snap socket of its part. |
| What is reusable? | The one list of geometry bindings and its one evaluation; any package can name these targets. |
| What is declared? | Target, component, parameter, multiplier and offset, in the package. |
| How does it execute? | The bundle admits it; compile, bench and put-down evaluate it at the part's settings. The worker sees plain numbers. |
| Who owns changes? | The part's settings in the construction. Reset compiles the same settings again. |
| What proves generality? | No element name in the engine; thirteen other packages use the same list; the refusals are tested on a made-up package. |
| What is deleted? | `ColliderParameterBinding`, `SocketParameterBinding`, `PortPositionBinding` and every member that carried them. |
| What remains uncertain? | Independent review and the live playtest. |

## Verification

Commands and results are in the [run log](run-logs/conveyor-dimensions.md). Shared engine code changes, so one full round is owed on the final reviewed commit.

**Acceptance-to-test table**

| Row | Test |
| --- | --- |
| D1 | `ConveyorTests.LengthAndWidth_ResizeTheBelt` |
| D2 | `ConveyorTests.LengthAndWidth_MoveTheRollerThePortsAndTheRims` |
| D3 | `ConveyorTests.ABallCrossesATenMetreBeltAndFallsOffItsEnd` |
| D4 | `ConveyorTests.AMotorDrivesAResizedConveyorThroughItsMovedInput` |
| D5 | `VisibleSolidColliderTests.EverySolidArtPartHasItsColliderAndNoColliderReachesBeyondTheArt` (`conveyor`), `ConveyorArtTests.ResizingMovesTheDrawnRollerAndBeltAtOnce` |
| D6 | `ConveyorTests.TheRollersMassGrowsWithItsLength` |
| D7 | `ConveyorTests.SaveLoadRoundtrip_PreservesParametersAndMechanicalConnections`, `ConveyorTests.ResetAndReplay_RestoresExactAuthoredState` |
| D8 | `ConveyorTests.InvalidParameters_RefusedAtomically` |
| R4a | `ConveyorTests.StalledBelt_HoldsItsShaftAndIsNotChargedAsIfItRan` |
| R4b | `ConveyorTests.UndersideContact_IsNotDriven` |
| G1 | `BundleValidatorTests` (geometry binding rows) |
| G2 | `PlacementPoseTests.ADroppedWeightRestsOnThePlateFaceUprightOnItsBaseAndOnItsSide` |
| G3 | `PutDownTests.APartPointedAtTheBareBenchNeverClimbs` (the two Conveyor cases) |
| G4 | `IndependentSignalCompositionTests.IndependentLogicCompilesRunsAndRetainsNodeProvenanceAcrossTheCascade`, `SignalBundleValidatorTests.ABodylessPartBindsItsPortsAndNoPhysicalGeometry` |
