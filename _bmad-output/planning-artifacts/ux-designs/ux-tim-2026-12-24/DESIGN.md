---
name: Curious Contraptions, connecting parts
description: Tools at the top of the page, and strands that a first-time player can lay, change and lengthen on the bench itself.
status: proposed
updated: 2026-12-25
colors:
  power: '#de7058'
  signal: '#f7cb52'
  rope: '#9c743f'
  rope-twist: '#d69c47'
  turning: '#293954'
  edge: '#293954'
  open-fill: '#fff8e9'
  lit: '#efffbd'
  refusal-edge: '#de7058'
  label-ink: '#25344b'
typography:
  point-name: { fontFamily: system-ui, fontSize: 14px, fontWeight: 600 }
  tool: { fontFamily: system-ui, fontSize: 16px, fontWeight: 650 }
  part-name: { fontFamily: system-ui, fontSize: 15px, fontWeight: 600 }
  second-line: { fontFamily: system-ui, fontSize: 13px }
rounded: { panel: 10px }
spacing: { mark: 28, mark-reach: 24, strand-reach: 22, missing-mark: 20, tool-height: 48, list-width: 250, list-row: 42, list-picture: 28 }
components:
  tool-taken: { fill: '{colors.lit}', edge: '{colors.edge}' }
  point-gives: { fill: the kind's colour, edge: '{colors.edge}' }
  point-takes: { fill: '{colors.open-fill}', rim: the kind's colour, edge: '{colors.edge}' }
  point-lit: { ring: '{colors.lit}' }
  refusal: { fill: '{colors.open-fill}', edge: '{colors.refusal-edge}' }
---

# DESIGN: connecting parts

A working document. The binding look is [Connection Kinds](../../../../docs/design/visual-and-ux-design.md#connection-kinds); if the two differ, that one counts.

## Brand & Style

Quiet and toy-like, as the rest of the game. The bench explains itself; panels do not. Only the approved palette is used.

## Colors

- Power is `{colors.power}`, the colour of the battery. Today power and belts are both navy and cannot be told apart.
- A signal is `{colors.signal}`, the gold it always had. Today it has a pale tint that almost disappears on the bench.
- A rope is `{colors.rope}` with a `{colors.rope-twist}` twist. The present ochre alone is too near to gold.
- Turning is `{colors.turning}`, as a dark belt is.
- `{colors.edge}` surrounds every mark and strand, because the bench is almost white and the sky is light blue.

## Typography

Tools use `{typography.tool}`, the parts list `{typography.part-name}`, names of points `{typography.point-name}`. Nothing is smaller than 13 pixels.

## Layout & Spacing

The page fills the window. Up to 1440 × 900 a layout unit is one CSS pixel. The tools stand between the level picker and Goal. Four with their keys take about 545 units and fit at 1280. A fifth does not, so below 1440 the title of the game then gives its place. Marks stand on their sockets; those closer than 48 units move apart with a thin line. The length card of a strand stands beside its middle and covers none of its marks.

## Elevation & Depth

Marks and names are drawn over the parts. A strand is part of the bench and may pass behind a part, but a selected one shows through.

## Shapes

Square, diamond, circle, hexagon: they differ without colour, and at 20 units.

## Components

Pictures at 1366 × 650, twice as fine: [today](mockups/tools-0-today.png), [at rest](mockups/tools-1-at-rest.png), [the rope tool](mockups/tools-2-rope-tool.png), [over pulleys and a knot](mockups/tools-3-over-pulleys-and-a-knot.png), [a rope being edited](mockups/tools-4-editing-lengths.png), [a loose power cord](mockups/tools-5-loose-power-cord.png). The first is a real picture of the game. In the others the parts are cut out of real pictures and the rest is drawn; lengths and words in them are examples. The marks, colours and shapes of the kinds: [the four kinds](mockups/5-four-kinds.png). The rules count.

## Do's and Don'ts

- Do show what fits where the player is looking. Don't list sockets in a panel.
- Do keep the pointer clear of the words.
- Don't show rings, points and arrows at the same time.
- Don't use a colour without its shape.
- Don't let anything pulse or flow to call for attention.
