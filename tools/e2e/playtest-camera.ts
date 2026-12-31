// Where a bench point appears on a 1440 x 900 page, from the documented camera (docs/design/visual-and-ux-design.md, section 6):
// orthographic, azimuth 0.6 rad and elevation 0.48 rad in the angled 3D view, 0 and 0 in the front view. It follows only what the player did.

export type Point = readonly [x: number, y: number, z: number];
export type ScreenPoint = readonly [x: number, y: number];
export type Axis = 0 | 1 | 2;

/** The part of the page that no control covers (ui/PageLayout.cs, Bench): its middle and its size. */
const free = { x: 853, y: 423, width: 1142, height: 698 };
/** The corners of the bench top (engine/Workbench.cs). */
const corners: readonly Point[] = [[-8.4, -0.46, -4.9], [8.4, -0.46, -4.9], [8.4, -0.46, 4.9], [-8.4, -0.46, 4.9]];

const clamp = (value: number, low: number, high: number) => Math.min(high, Math.max(low, value));

export class Camera {
    azimuth: number;
    elevation: number;
    /** Metres of bench from the top of the page to its bottom. */
    height: number;
    /** The bench point in the middle of the free part of the page. */
    private readonly focus: Point;

    /** The view opens with the whole bench in the free part of the page (ui/OpeningView.cs). A lesson with parts high above the bench
     *  opens a little differently, because those parts are shown too. */
    constructor(azimuth = 0.6, elevation = 0.48) {
        this.azimuth = azimuth; this.elevation = elevation;
        const seen = corners.map(corner => this.flat(corner)), across = seen.map(([right]) => right), up = seen.map(([, rise]) => rise);
        const [left, right, low, high] = [Math.min(...across), Math.max(...across), Math.min(...up), Math.max(...up)];
        this.height = clamp(Math.max((right - left) * 1.06 / free.width, (high - low) * 1.06 / free.height) * 900, 13.8, 22);
        const [aside, rise] = [(left + right) / 2, (low + high) / 2];
        this.focus = [
            aside * Math.cos(azimuth) - rise * Math.sin(azimuth) * Math.sin(elevation), rise * Math.cos(elevation),
            -aside * Math.sin(azimuth) - rise * Math.cos(azimuth) * Math.sin(elevation),
        ];
    }

    get pixelsPerMetre(): number { return 900 / this.height; }

    /** A right-drag by this many pixels. */
    drag(right: number, down: number): void {
        this.azimuth -= right * 0.006;
        this.elevation = clamp(this.elevation + down * 0.004, 0.2, 1.2);
    }
    /** One press of a menu step-turn button. */
    step(direction: 1 | -1): void {
        this.azimuth += direction * Math.PI / 4;
        this.elevation = Math.max(0.35, this.elevation);
    }
    /** Wheel notches; positive shows more of the bench. */
    zoom(notches: number): void { this.height = clamp(this.height + 0.6 * notches, 8, 22); }

    /** How far to the right and how high the eye sees a point, in metres. */
    private flat([x, y, z]: Point): ScreenPoint {
        const towards = x * Math.sin(this.azimuth) + z * Math.cos(this.azimuth);
        return [x * Math.cos(this.azimuth) - z * Math.sin(this.azimuth), y * Math.cos(this.elevation) - towards * Math.sin(this.elevation)];
    }
    screen(at: Point): ScreenPoint {
        const [right, up] = this.flat(at), [middle, level] = this.flat(this.focus);
        return [free.x + this.pixelsPerMetre * (right - middle), free.y - this.pixelsPerMetre * (up - level)];
    }
}
