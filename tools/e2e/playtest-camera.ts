// Where a bench point appears on a 1440 x 900 page, from the documented opening camera (docs/design/visual-and-ux-design.md, section 6):
// orthographic, azimuth 0.6 rad and elevation 0.48 rad. The player leaves the view as it opens.

export type Point = readonly [x: number, y: number, z: number];
export type ScreenPoint = readonly [x: number, y: number];
export enum Axis { X, Y, Z }

const azimuth = 0.6, elevation = 0.48;
/** The part of the page that no control covers (ui/PageLayout.cs, Bench): its middle and its size. */
const free = { x: 853, y: 423, width: 1142, height: 698 };
/** The corners of the bench top (engine/Workbench.cs). */
const corners: readonly Point[] = [[-8.4, -0.46, -4.9], [8.4, -0.46, -4.9], [8.4, -0.46, 4.9], [-8.4, -0.46, 4.9]];

/** How far to the right and how high the eye sees a point, in metres. */
function flat([x, y, z]: Point): ScreenPoint {
    const towards = x * Math.sin(azimuth) + z * Math.cos(azimuth);
    return [x * Math.cos(azimuth) - z * Math.sin(azimuth), y * Math.cos(elevation) - towards * Math.sin(elevation)];
}

// The view opens with the whole bench in the free part of the page (ui/OpeningView.cs). A lesson with parts high above the bench opens a
// little differently, because those parts are shown too.
const across = corners.map(corner => flat(corner)[0]), upwards = corners.map(corner => flat(corner)[1]);
const [left, right, low, high] = [Math.min(...across), Math.max(...across), Math.min(...upwards), Math.max(...upwards)];
/** Metres of bench from the top of the page to its bottom. */
const height = Math.min(22, Math.max(13.8, (right - left) * 1.06 / free.width * 900, (high - low) * 1.06 / free.height * 900));
const pixelsPerMetre = 900 / height;

export function onScreen(at: Point): ScreenPoint {
    const [aside, up] = flat(at);
    return [free.x + pixelsPerMetre * (aside - (left + right) / 2), free.y - pixelsPerMetre * (up - (low + high) / 2)];
}
