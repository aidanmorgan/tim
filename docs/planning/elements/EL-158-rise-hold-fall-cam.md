# EL-158 · Rise-hold-fall cam — named-identity spec

**Current delivery (31 December 2026):** built in element batch 4, contract `_bmad-output/implementation-artifacts/spec-element-batch-4.md`, which holds review, publication and playtest state. [Ledger entry](../invest/named-elements.md#element-158). Values are f32. Browser qualification is pending post-catalogue.

## 1. Identity and disposition

| Field | Value |
| --- | --- |
| ID / name / type | EL-158 · Rise-hold-fall cam · Mechanical. The player sees "Hold cam" |
| Requirement anchor | [element-158](../requirements.md#element-158) (`sequence-task-711`); scope indexes [todo-424](../requirements.md#todo-424) and [todo-375](../requirements.md#todo-375) |
| Owner | [S346](../invest/scope-corrections.md#s346); slice `named-el-158` |
| Disposition | One of three cams; the stand, table, port and materials are those of [EL-156](EL-156-single-lobe-cam.md) |
| Package | id `pausing_cam`, directory `elements/PausingCam/` |

## 2. Declaration

As [EL-156](EL-156-single-lobe-cam.md#2-declaration), with these differences:

- **Lobe (body 2, hinge).** A round hub of radius 0.18 m about the axle, and a broad lobe: thirteen upright rods of radius 0.0625 m, side by side on a quarter circle of radius 0.24 m about the axle. Their outer edge is an arc about the axle within half a millimetre. The lobe hangs down at the start.
- **Table.** It rests 0.18 m above the axle.
- **Palette.** Motion, order 128. **Icon:** a table on a broad fan-shaped lobe.
- **Art.** The table is coral. A gold bar lies at each end of the base. A gold mark shows the middle of the lobe.

### Behaviour and numbers

- The table stays down for most of the turn, rises 0.122 m, is held there for 0.31 of a turn and goes down again, in both directions.
- The hold is a share of the turn: at twice the speed it lasts half as long.
- A ball on the table begins to hop at about 6.5 rad/s, one turn a second; the text tells this figure. The table itself keeps to the lobe up to about 8 rad/s. Above that it jumps; it stays between its guides at the Motor's fastest.
- It carries a Tennis ball and a Cannonball at the Motor's own setting. A Motor of 0.45 N·m turns it 1.25 rad, until the lobe meets the table, and stops there.

**Decisions.** Those of EL-156. The profile is made of round solids because the engine has no solid with a free outline; the drawn lobe is the same thirteen rods.

## 3. Engine capabilities

Those of [EL-156](EL-156-single-lobe-cam.md#3-engine-capabilities). Contact passes from rod to rod without a step: the table is at most 1 mm off the outline at 6 rad/s. Nothing is missing, and the conformance statement is the same.

## 4. Sources

[element-158](../requirements.md#element-158): "A declared dwell sector physically retains follower height"; "Changing shaft speed changes dwell time; no hidden timer". Campaign: "each cam profile", first use levels 31–40, reuse 41–50, 61–90 and 136–150.

## 5. Acceptance

The rows of [EL-156](EL-156-single-lobe-cam.md#5-acceptance), each with its case for `pausing_cam`. Row C2h is this part's own: the hold, its share of the turn at two speeds, and the single cam as the control.

## 6. Open questions

None.

## Package source binding

**Package:** pausing_cam.
**Named identity:** [EL-158](../invest/named-elements.md#element-158).
**Acceptance:** [element-158](../requirements.md#element-158), [sequence-task-711](../requirements.md#sequence-task-711).
**Decision:** [S346](../invest/scope-corrections.md#s346).
**Mode records:** Configuration=Fixed.
