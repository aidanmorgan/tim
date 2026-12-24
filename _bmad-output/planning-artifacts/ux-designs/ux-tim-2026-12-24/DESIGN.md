---
name: Curious Contraptions, connecting parts
description: Sockets, strands and reasons that a first-time player can see and press on the bench itself.
status: proposed
updated: 2026-12-24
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
  second-line: { fontFamily: system-ui, fontSize: 12.5px }
rounded: { panel: 10px }
spacing: { mark: 28, mark-reach: 24, strand-reach: 22, missing-mark: 20, finger-clearance: 28 }
components:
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

Names of points use `{typography.point-name}`, so on a phone they are about 17 CSS pixels high.

## Layout & Spacing

Sizes are layout units. On a small page one unit is 1.2 CSS pixels, so a mark is 34 pixels wide and is pressed within 29 pixels of its middle: a 58 pixel target. At the default zoom of an upright phone that covers about 3 m of the bench (calculated in the review, not measured), more than most parts. So marks stand outside the part's outline and leave its middle free for dragging it.

## Elevation & Depth

Marks and names are drawn over the parts. A strand is part of the bench and may pass behind a part, but a selected one shows through.

## Shapes

Square, diamond, circle, hexagon: they differ without colour, and at 20 units.

## Components

See the pictures: [part selected](mockups/1-part-selected-desktop.png), [wire being drawn](mockups/2-wire-being-drawn-desktop.png), [refusal](mockups/3-refusal-desktop.png), [connected machine](mockups/4-connected-machine-desktop.png), [the four kinds](mockups/5-four-kinds.png); each moment also for a [phone](mockups/1-part-selected-phone.png). The left side is a real picture of the live game, the right side is drawn over one. The pictures were made before the review: they show marks at the sockets, and one older sentence. The rules count.

## Do's and Don'ts

- Do show what fits where the player is looking. Don't list sockets in a panel.
- Do keep a finger's width clear between finger and words.
- Don't show rings, points and arrows at the same time.
- Don't use a colour without its shape.
- Don't let anything pulse or flow to call for attention.
