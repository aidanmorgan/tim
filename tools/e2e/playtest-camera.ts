// Where a bench point appears on a 1440 x 900 page in the angled 3D view, from the documented camera (docs/design/visual-and-ux-design.md,
// section 6): orthographic, looking at (0, 3.6, 0), azimuth 0.6 rad, elevation 0.48 rad, 13.8 m high. It follows only what the player did.

export type Point = readonly [x: number, y: number, z: number];
export type ScreenPoint = readonly [x: number, y: number];
export type Axis = 0 | 1 | 2;

const clamp = (value: number, low: number, high: number) => Math.min(high, Math.max(low, value));

export class Camera {
    azimuth = 0.6;
    elevation = 0.48;
    /** Metres of bench from the top of the page to its bottom. */
    height = 13.8;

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

    screen([x, y, z]: Point): ScreenPoint {
        const up = y - 3.6, right = x * Math.cos(this.azimuth) - z * Math.sin(this.azimuth);
        const towards = x * Math.sin(this.azimuth) + z * Math.cos(this.azimuth);
        const rise = up * Math.cos(this.elevation) - towards * Math.sin(this.elevation);
        return [720 + this.pixelsPerMetre * right, 450 - this.pixelsPerMetre * rise];
    }
}
