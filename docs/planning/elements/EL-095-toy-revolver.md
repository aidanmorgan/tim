# EL-095 · Toy revolver — named-identity spec

**Current delivery (1 January 2027):** built in element batch 5, contract `_bmad-output/implementation-artifacts/spec-element-batch-5.md`, which holds review, publication and playtest state. [Ledger entry](../invest/named-elements.md#element-095). Values are f32. Browser qualification is pending post-catalogue.

**Safety boundary.** A toy that pushes a ball the player has loaded. It creates no projectile and models no real mechanism.

## 1. Identity and disposition

| Field | Value |
| --- | --- |
| ID / name / type | EL-095 · Toy revolver · Specialist. The player sees "Ball blaster" |
| Requirement anchor | [element-095](../requirements.md#element-095) (`sequence-task-648`); scope index [todo-197](../requirements.md#todo-197) |
| Owner | [S665](../invest/scope-corrections.md#s665); slice `named-el-095` |
| Disposition | Single element. The [Toy cannon](CAT-016-cannon.md) shoots balls 0.6 to 0.84 m wide and needs a power wire; the blaster shoots Tennis balls and Baseballs, needs no power wire and has a limited number of shots |
| Package | id `toy_revolver`, directory `elements/ToyRevolver/` |

## 2. Declaration

- **Interfaces.** `IEnergyStoreElement`, `IChamberRegionElement`, `IFiniteWorkActuatorElement`, `ISupplyElement`, `ISignalElement`, `ISceneGeometryElement`.
- **Body.** One static body: a clear barrel along X with a bore of 0.56 m, closed at the back, a drum of six rods around it, a muzzle ring, grip and foot.
- **Chamber.** The rear of the barrel. It takes one ball 0.45 to 0.55 m wide that is nearly at rest.
- **Shot.** A store of 8 J, filled from the blaster's own supply, pushes the ball out at up to 12 m/s. A Tennis ball leaves at 6.8 m/s.
- **One ball at a time.** With two balls in the barrel it cannot tell which one to shoot, so it answers every signal with "ambiguous" and shoots neither, also when the second ball rolls in behind the first. A shot does not free it. The player goes back to building and takes one ball out; a Reset only puts both balls back where the Run started. The description says to load one.
- **Port.** `ActivationIn` "Fire" at the foot of the grip.

| Parameter | Type, unit | Range | Default | Reason |
| --- | --- | --- | --- | --- |
| `magazine`, "Energy held" | Real, J | 8 to 98 | 50 | 50 is six shots, 8 is one, 98 is twelve |
| `charge_power`, "Charging power" | Real, W | 4 to 32 | 16 | Ready again after half a second at 16 W, two seconds at 4 W |
| `initial_charge`, "Charge at start" | Real | 0 to 1 | 1 | How full it is at Run |
| `enabled`, "Charging" | Choice | Disabled, Enabled | Enabled | Changeable during a Run |

- **Presentation.** The lamp is blue with a ball in the barrel and gold when it is ready to shoot. Six dots on the grip go out as the supply runs down. The trigger moves with each shot.
- **Palette.** Motion, order 173. **Icon:** the blaster with a ball before its mouth.
- **Art.** Clear cyan barrel, cream drum, coral ring and trigger, navy grip. The dots are printed; the trigger moves and is decoration; every other drawn solid has its collider.

## 3. Engine capabilities

| Capability | Mark | Test |
| --- | --- | --- |
| A finite supply inside a part that fills the part's own shot store | present | `ToyRevolverTests.ItHoldsEnoughForSoManyShots` |
| A chamber, a store and a finite-work actuator, as in the Toy cannon | present | `ASignalShootsTheLoadedBall` |

Nothing is missing. **Conformance:** declaration data only; chamber, store, finite-work, supply and signal laws. No element code, callback or engine branch.

## 4. Sources

[element-095](../requirements.md#element-095): "Finite toy launcher supplies bounded work to declared physical payloads"; "Empty or uncharged state cannot manufacture a projectile".

## 5. Acceptance

| Row | Given / Then | Control and boundary | Test |
| --- | --- | --- | --- |
| A1, A10 | A signal shoots the loaded ball along the barrel, a Baseball faster than a Tennis ball | Twice over a Reset and after a load | `ToyRevolverTests.ASignalShootsTheLoadedBall` |
| A2, A3, A6, A7, A8 | It shoots nothing, then or later, when it is empty, not charged, not yet charged, given a Basketball, blocked, or holding a second ball, placed there or rolled in behind the first | A1 | `ItShootsOnlyAReadyBall` |
| A4, A4b | Pointing up it catches its ball and shoots it again until its supply is used: six times, or twelve with 98 J | Then it answers "not charged", its lamp stays dark and its six dots are out | `ItHoldsEnoughForSoManyShots` |
| A9 | Values outside their ranges and a power wire on Fire are refused | — | `WrongSettingsAndConnectionsAreRefused` |
| A13 | Every drawn solid is solid, and the dots are printed on the grip | — | `VisibleSolidColliderTests` row and `TheDotsArePrinted` |

## 6. Open questions

None.

## Package source binding

**Package:** toy_revolver.
**Named identity:** [EL-095](../invest/named-elements.md#element-095).
**Acceptance:** [element-095](../requirements.md#element-095), [sequence-task-648](../requirements.md#sequence-task-648).
**Decision:** [S665](../invest/scope-corrections.md#s665).
**Mode records:** Configuration=Adjustable.
