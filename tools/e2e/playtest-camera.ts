// Where a bench point appears on the page, from the documented angle of the view (docs/design/visual-and-ux-design.md, section 6):
// orthographic, azimuth 0.6 rad and elevation 0.48 rad. How large and how high the bench is shown depends on what stands on it, because
// the page opens with everything in sight (ui/OpeningView.cs), so that is measured on the picture. The player never turns the view.

export type Point = readonly [x: number, y: number, z: number];
export type ScreenPoint = readonly [x: number, y: number];
export enum Axis { X = 0, Y = 1, Z = 2 }
/** The edges of the bench top on the page, in pixels. */
export interface Edges { readonly left: number; readonly right: number; readonly top: number; readonly bottom: number }

const azimuth = 0.6, elevation = 0.48;
/** The corners of the bench top (engine/Workbench.cs). */
const corners: readonly Point[] = [[-8.4, -0.46, -4.9], [8.4, -0.46, -4.9], [8.4, -0.46, 4.9], [-8.4, -0.46, 4.9]];

/** How far to the right and how high the eye sees a point, in metres. */
function flat([x, y, z]: Point): ScreenPoint {
    const towards = x * Math.sin(azimuth) + z * Math.cos(azimuth);
    return [x * Math.cos(azimuth) - z * Math.sin(azimuth), y * Math.cos(elevation) - towards * Math.sin(elevation)];
}
const across = corners.map(corner => flat(corner)[0]), upwards = corners.map(corner => flat(corner)[1]);
const [left, right, low, high] = [Math.min(...across), Math.max(...across), Math.min(...upwards), Math.max(...upwards)];

export type View = (at: Point) => ScreenPoint;
/** The view in which the bench top has these edges; null when they do not fit the documented angle, as in a lesson that names its own. */
export function viewOf(seen: Edges): View | null {
    const pixelsPerMetre = (seen.right - seen.left) / (right - left), upright = (seen.bottom - seen.top) / (high - low);
    if (Math.abs(upright / pixelsPerMetre - 1) > 0.02) return null;
    return at => {
        const [aside, up] = flat(at);
        return [seen.left + pixelsPerMetre * (aside - left), seen.top + pixelsPerMetre * (high - up)];
    };
}
