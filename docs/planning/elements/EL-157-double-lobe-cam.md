# EL-157 · Double-lobe cam — named-identity spec

**Current delivery (31 December 2026):** built in element batch 4, contract `_bmad-output/implementation-artifacts/spec-element-batch-4.md`, which holds review, publication and playtest state. [Ledger entry](../invest/named-elements.md#element-157). Values are f32. Browser qualification is pending post-catalogue.

## 1. Identity and disposition

| Field | Value |
| --- | --- |
| ID / name / type | EL-157 · Double-lobe cam · Mechanical |
| Requirement anchor | [element-157](../requirements.md#element-157) (`sequence-task-710`); scope indexes [todo-424](../requirements.md#todo-424) and [todo-375](../requirements.md#todo-375) |
| Owner | [S345](../invest/scope-corrections.md#s345); slice `named-el-157` |
| Disposition | One of three cams; the stand, table, port and materials are those of [EL-156](EL-156-single-lobe-cam.md) |
| Package | id `twin_cam`, directory `elements/TwinCam/` |

## 2. Declaration

As [EL-156](EL-156-single-lobe-cam.md#2-declaration), with these differences:

- **Lobe (body 2, hinge).** Two round discs of radius 0.18 m, their middles 0.12 m to each side of the axle. They lie level at the start and are balanced about the axle.
- **Table.** It rests 0.18 m above the axle.
- **Palette.** Motion, order 127. **Icon:** a table on two joined lobes.
- **Art.** The table is cyan. Two gold knobs stand at each end of the base. Each lobe has a gold mark at its tip, and the spoke on the belt wheel lies along both lobes.

### Behaviour and numbers

- Turned by the angle θ, the table stands 0.12 × |sin θ| m above its rest: 0.12 m at the top, twice a turn, in both directions.
- A ball on the table begins to hop at about 9.4 rad/s, one and a half turns a second; the text tells this figure. The table itself keeps to the lobes up to about 11 rad/s. Above that it jumps; it stays between its guides at the Motor's fastest.
- It carries a Tennis ball and a Cannonball at the Motor's own setting. It needs over 1 N·m to start: a Motor of 0.45 N·m does not turn it.

**Decisions.** Those of EL-156, with a lift of 0.12 m: two lobes of 0.15 m would not fit between the axle and the base.

## 3. Engine capabilities

Those of [EL-156](EL-156-single-lobe-cam.md#3-engine-capabilities). Nothing is missing, and the conformance statement is the same.

## 4. Sources

[element-157](../requirements.md#element-157): "Two geometric lobes drive two separately observable lifts per revolution"; "One revolution cannot be recorded as a single-lobe cycle". Campaign: "each cam profile", first use levels 31–40, reuse 41–50, 61–90 and 136–150.

## 5. Acceptance

The rows of [EL-156](EL-156-single-lobe-cam.md#5-acceptance), each with its case for `twin_cam`. Row C1 counts six lifts in three turns, where the single cam has three.

## 6. Open questions

None.

## Package source binding

**Package:** twin_cam.
**Named identity:** [EL-157](../invest/named-elements.md#element-157).
**Acceptance:** [element-157](../requirements.md#element-157), [sequence-task-710](../requirements.md#sequence-task-710).
**Decision:** [S345](../invest/scope-corrections.md#s345).
**Mode records:** Configuration=Fixed.
