// A person playing Curious Contraptions in Chrome: pointer, wheel and keyboard on the visible controls only, judged from what the
// screen shows. No game script, debug port, storage edit or test-only address. macOS text recognition reads the canvas text, so the
// player finds buttons by their label and reads the status line after every action: a bench that dies leaves the console clean.
import { execFile } from 'node:child_process';
import { appendFileSync, mkdtempSync, readFileSync, writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { promisify } from 'node:util';
import type { BrowserContext, Page } from 'playwright';
import { Camera } from './playtest-camera.ts';
import type { Axis, Point, ScreenPoint } from './playtest-camera.ts';

const requireMcp = createRequire('/opt/homebrew/lib/node_modules/@playwright/mcp/package.json');
const { chromium } = requireMcp('playwright') as typeof import('playwright');
const execute = promisify(execFile);

type PortDirection = 'Input' | 'Output' | 'Bidirectional';
interface ShippedPort { readonly Id: string; readonly Domain: string; readonly Direction: PortDirection; readonly Presentation: { readonly GlyphPath: string | null } }
interface ShippedParameter { readonly Key: string; readonly Options: readonly string[]; readonly Default: number }
export interface ShippedPart {
    readonly Metadata: { readonly Id: string; readonly Category: string; readonly DisplayName: string; readonly PaletteOrder: number; readonly Parameters: readonly ShippedParameter[] };
    readonly Ports: readonly ShippedPort[];
}

const categories = ['Motion', 'Goals', 'Power', 'Control', 'Structure'];

/** Every shipped part in palette order, from the element bundle the build writes. */
export function shippedParts(repository: URL): readonly ShippedPart[] {
    const bundle = JSON.parse(readFileSync(new URL('elements/elements.bundle.json', repository), 'utf8')) as { Elements: ShippedPart[] };
    const group = (part: ShippedPart) => {
        const index = categories.indexOf(part.Metadata.Category);
        if (index < 0) throw new Error(`${part.Metadata.Id} has the unknown palette category ${part.Metadata.Category}.`);
        return index;
    };
    return bundle.Elements.toSorted((a, b) => group(a) - group(b) || a.Metadata.PaletteOrder - b.Metadata.PaletteOrder);
}

/** The part ids the named lesson's palette offers, from the shipped lesson list. */
function offered(title: string): ReadonlySet<string> {
    const lessons = JSON.parse(readFileSync(new URL('../../content/puzzles.json', import.meta.url), 'utf8')) as { title: string; inventory: readonly { part: string }[] }[];
    const lesson = lessons.find(candidate => candidate.title === title);
    if (lesson === undefined) throw new Error(`No shipped lesson is called ${title}.`);
    return new Set(lesson.inventory.map(entry => entry.part));
}

export interface Region { readonly x: number; readonly y: number; readonly width: number; readonly height: number }
/** Text on the screen: its left edge, centre and right edge in page pixels. */
export interface Seen { readonly text: string; readonly left: number; readonly x: number; readonly y: number; readonly right: number }
export interface Placed {
    readonly part: ShippedPart; readonly x: number; readonly y: number; readonly z?: number; readonly settings: Map<string, number>;
    /** Where the player saw the part when it was put down by pointing; it holds while the view and the part stay as they are. */
    readonly seen?: ScreenPoint;
}
/** One click with a new part: where its preview and then the part itself were seen, and the status line. */
export interface PutDown { readonly preview: Region | null; readonly seen: Region | null; readonly said: string }
/** A fault the status line showed, and what the player had just done. */
export interface Fault { readonly after: string; readonly line: string }

const pixelsPerMetre = 900 / 13.8;
/** The height of the bench top (m). */
const benchTop = -0.46;
/** Where a new part goes in the angled view: onto the bench under the pointer, or, on pages before that rule, 3 m above the bench. */
const ontoBench = process.env.PLAYTEST_PLACING === 'bench';
const dock: Region = { x: 24, y: 94, width: 420, height: 782 };
const statusLine: Region = { x: 330, y: 862, width: 780, height: 34 };
export const bench: Region = { x: 300, y: 80, width: 1130, height: 720 };
const faultWords = /fault|stopped|capacity|retired|reversed|failed|refused|rejected|missing|exception|error|cannot|invalid|unavailable|no longer/i;

// JavaScript for Automation: prints each recognised line with its box, as fractions of the picture measured from the bottom left.
const recognise = `ObjC.import('Vision');
function run([path]) {
    const handler = $.VNImageRequestHandler.alloc.initWithURLOptions($.NSURL.fileURLWithPath(path), $());
    const request = $.VNRecognizeTextRequest.alloc.init; request.usesLanguageCorrection = false;
    handler.performRequestsError($.NSArray.arrayWithObject(request), null);
    const lines = [];
    for (let i = 0; i < request.results.count; i++) {
        const line = request.results.objectAtIndex(i), box = line.boundingBox;
        lines.push({ text: ObjC.unwrap(line.topCandidates(1).objectAtIndex(0).string), left: box.origin.x, bottom: box.origin.y, width: box.size.width, height: box.size.height });
    }
    return JSON.stringify(lines);
}`;

/** Letters and digits only, with the shapes text recognition confuses (I, l, 1 and O, 0) made equal. */
const plain = (text: string) => text.toLowerCase().replace(/[^a-z0-9]/g, '').replace(/[i1]/g, 'l').replace(/0/g, 'o');

/** The filled cells joined to this one, corners included. They are emptied, so that no cell is counted twice. */
function takePatch(filled: boolean[], across: number, start: number): number[] {
    const patch = [start]; filled[start] = false;
    for (const at of patch) for (const row of [-1, 0, 1]) for (const column of [-1, 0, 1]) {
        const next = at + row * across + column;
        if (Math.abs(next % across - at % across) > 1 || !filled[next]) continue;
        filled[next] = false; patch.push(next);
    }
    return patch;
}

/** The largest group of joined cells: the part that was put down. Empty when no cell is filled. */
function largestPatch(filled: boolean[], across: number): number[] {
    let largest: number[] = [];
    for (let start = 0; start < filled.length; start++) {
        if (!filled[start]) continue;
        const patch = takePatch(filled, across, start);
        if (patch.length > largest.length) largest = patch;
    }
    return largest;
}

/** Whether a long label was read with one wrong letter, such as "Contigure". */
const nearly = (read: string, wanted: string) =>
    wanted.length >= 8 && read.length === wanted.length && [...read].filter((letter, index) => letter !== wanted[index]).length === 1;

/** The colours of the arrows and rings: red along X, green upwards, blue along Z. */
const handleColours = [[222, 112, 88], [98, 170, 120], [91, 156, 219]] as const;
/** The arrows are drawn in one flat colour each; a looser match also takes the foot of a Signal lamp for the green one. */
const isHandle = (colour: readonly number[], axis: Axis): boolean => colour.every((channel, index) => Math.abs(channel - handleColours[axis][index]) < 12);

const centre = (placed: Placed): Point => [placed.x, placed.y, placed.z ?? 0];
const along = ([x, y, z]: Point, axis: Axis, metres: number): Point =>
    [x + (axis === 0 ? metres : 0), y + (axis === 1 ? metres : 0), z + (axis === 2 ? metres : 0)];

export class Player {
    readonly page: Page;
    readonly consoleProblems: string[] = [];
    readonly faults: Fault[] = [];
    readonly statusLines = new Set<string>();
    private readonly context: BrowserContext;
    private readonly eye: Page;
    private readonly parts: readonly ShippedPart[];
    private readonly output: string;
    /** The part ids a lesson's short palette offers; null in free play, which offers every part and scrolls. */
    private lesson: ReadonlySet<string> | null = null;
    private layer = 0;
    /** The camera of the angled 3D view, or null in the front view. */
    private camera: Camera | null = new Camera();
    private readonly scratch = mkdtempSync(join(tmpdir(), 'playtest-'));

    private constructor(context: BrowserContext, page: Page, eye: Page, parts: readonly ShippedPart[], output: string) {
        this.context = context; this.page = page; this.eye = eye; this.parts = parts; this.output = output;
        // Everything the page writes to its console is kept beside the pictures; only errors and warnings count as problems.
        const keep = (line: string) => { appendFileSync(join(output, 'console.log'), `${new Date().toISOString()} ${line}\n`); };
        keep('page opened'); page.on('console', message => { keep(`[${message.type()}] ${message.text()}`); }); page.on('pageerror', error => { keep(`[page error] ${error.message}`); });
        page.on('console', message => { if (message.type() === 'error' || message.type() === 'warning') this.consoleProblems.push(`[${message.type()}] ${message.text()}`); });
        page.on('pageerror', error => this.consoleProblems.push(`[page error] ${error.message}`));
        page.on('requestfailed', request => this.consoleProblems.push(`[request failed] ${request.url()} ${request.failure()?.errorText ?? ''}`));
    }

    /** Opens the game in the given profile folder: an empty folder is a first visit, the same folder again a return visit. */
    static async open(address: string, profile: string, parts: readonly ShippedPart[], output: string, headed = false): Promise<Player> {
        const context = await chromium.launchPersistentContext(profile, {
            channel: 'chrome', headless: !headed, viewport: { width: 1440, height: 900 },
            args: ['--disable-backgrounding-occluded-windows', '--disable-renderer-backgrounding'],
        });
        const eye = await context.newPage();
        const page = await context.newPage();
        const player = new Player(context, page, eye, parts, output);
        try { await page.goto(address); await player.waitUntilLoaded(); }
        catch (error) { await player.shot('did-not-load'); await context.close(); throw error; }
        return player;
    }

    async waitUntilLoaded(): Promise<void> {
        await this.page.locator('#status').waitFor({ state: 'detached', timeout: 900_000 }); // the whole game is some 54 MB, on a slow connection many minutes
        await this.wait(800);
    }
    async reload(): Promise<void> { await this.page.reload(); await this.waitUntilLoaded(); }
    /** Shift+Reload: Chrome fetches everything again. Its keyboard shortcut cannot be typed here, so Chrome is asked for the same reload. */
    async hardReload(): Promise<void> {
        const chrome = await this.context.newCDPSession(this.page);
        await Promise.all([this.page.waitForEvent('load', { timeout: 90_000 }), chrome.send('Page.reload', { ignoreCache: true })]);
        await chrome.detach();
        await this.waitUntilLoaded();
    }
    async close(): Promise<void> { await this.context.close(); }
    async wait(milliseconds: number): Promise<void> { await this.page.waitForTimeout(milliseconds); }

    async click(x: number, y: number): Promise<void> {
        await this.page.mouse.move(x, y); await this.wait(50);
        await this.page.mouse.down(); await this.wait(80);
        await this.page.mouse.up(); await this.wait(220);
    }
    async drag(from: readonly [number, number], to: readonly [number, number]): Promise<void> {
        await this.page.mouse.move(...from); await this.wait(60);
        await this.page.mouse.down(); await this.wait(80);
        await this.page.mouse.move(...to, { steps: 12 }); await this.wait(80);
        await this.page.mouse.up(); await this.wait(400);
    }
    async key(key: string): Promise<void> { await this.page.keyboard.press(key, { delay: 80 }); await this.wait(200); }
    private async wheel(x: number, y: number, notches: number): Promise<void> {
        await this.page.mouse.move(x, y); await this.wait(60);
        for (let i = 0; i < Math.abs(notches); i++) { await this.page.mouse.wheel(0, 100 * Math.sign(notches)); await this.wait(50); }
        await this.wait(120);
    }

    async shot(name: string): Promise<string> {
        const path = join(this.output, `${name}.png`);
        await this.page.screenshot({ path });
        return path;
    }
    async look(region: Region = bench): Promise<Buffer> { return await this.page.screenshot({ clip: region }); }

    /** The text a player can read in a region of the screen. */
    async read(region: Region): Promise<readonly Seen[]> {
        const path = join(this.scratch, 'seen.png');
        writeFileSync(path, await this.look(region));
        const { stdout } = await execute('/usr/bin/osascript', ['-l', 'JavaScript', '-e', recognise, path], { timeout: 60_000 });
        const lines = JSON.parse(stdout) as { text: string; left: number; bottom: number; width: number; height: number }[];
        return lines.map(line => ({
            text: line.text, left: region.x + line.left * region.width, x: region.x + (line.left + line.width / 2) * region.width,
            y: region.y + (1 - line.bottom - line.height / 2) * region.height, right: region.x + (line.left + line.width) * region.width,
        }));
    }
    private async find(label: string, region: Region, admits: (line: Seen) => boolean = () => true): Promise<Seen> {
        const wanted = plain(label);
        let seen: readonly Seen[] = [];
        // Recognition can drop a short word from a tall picture, so after a look at the whole region come its lower and upper parts.
        const half = region.height / 2;
        const looks = [region, { ...region, y: region.y + half, height: half }, { ...region, height: Math.min(half, 130), width: Math.min(region.width, 230) }, region];
        for (const look of looks) {
            seen = (await this.read(look)).filter(admits);
            const found = seen.find(line => plain(line.text) === wanted) ?? seen.find(line => nearly(plain(line.text), wanted))
                ?? seen.findLast(line => plain(line.text).startsWith(wanted))
                // An icon beside a label can be read as a letter or two before it.
                ?? seen.find(line => plain(line.text).endsWith(wanted) && plain(line.text).length <= wanted.length + 2);
            if (found !== undefined) return found;
            // A narrow panel wraps a long label: its second line stands centred just under the first.
            for (const first of seen) {
                const second = seen.find(line => line.y > first.y + 8 && line.y < first.y + 26 && Math.abs(line.x - first.x) < 30 && plain(first.text + line.text) === wanted);
                if (second !== undefined) return { ...first, text: `${first.text} ${second.text}`, y: (first.y + second.y) / 2 };
            }
            await this.wait(250);
        }
        throw new Error(`Cannot see "${label}" on the screen; it shows: ${seen.map(line => line.text).join(' | ')}`);
    }
    async clickText(label: string, region: Region = dock): Promise<void> {
        const found = await this.find(label, region);
        await this.click(found.x, found.y);
    }

    /** Reads the status line after an action, keeps it, and records a fault line with the action that caused it. */
    async checkStatus(action: string): Promise<string> {
        const line = (await this.read(statusLine)).map(seen => seen.text).join(' ');
        if (line !== '') this.statusLines.add(line);
        if (faultWords.test(line)) this.faults.push({ after: action, line });
        return line;
    }

    private async samplePixels(picture: Buffer): Promise<readonly number[]> {
        return await this.eye.evaluate(async data => {
            const image = new Image(); image.src = `data:image/png;base64,${data}`; await image.decode();
            const context = new OffscreenCanvas(image.width, image.height).getContext('2d');
            if (context === null) throw new Error('No 2D canvas to read a picture.');
            context.drawImage(image, 0, 0);
            return [...context.getImageData(0, 0, 1, 1).data];
        }, picture.toString('base64'));
    }
    /** The colours the player sees at points of the page. */
    private async colours(points: readonly ScreenPoint[]): Promise<readonly (readonly number[])[]> {
        return await this.eye.evaluate(async ([data, spots]) => {
            const image = new Image(); image.src = `data:image/png;base64,${data}`; await image.decode();
            const context = new OffscreenCanvas(image.width, image.height).getContext('2d');
            if (context === null) throw new Error('No 2D canvas to read a picture.');
            context.drawImage(image, 0, 0);
            return spots.map(([x, y]) => [...context.getImageData(Math.round(x), Math.round(y), 1, 1).data].slice(0, 3));
        }, [(await this.page.screenshot()).toString('base64'), points] as const);
    }
    /** The fraction of pixels that visibly differ between two pictures of one region. */
    async difference(before: Buffer, after: Buffer): Promise<number> {
        return await this.eye.evaluate(async ([a, b]) => {
            const pixels = async (data: string) => {
                const image = new Image(); image.src = `data:image/png;base64,${data}`; await image.decode();
                const context = new OffscreenCanvas(image.width, image.height).getContext('2d');
                if (context === null) throw new Error('No 2D canvas to compare pictures.');
                context.drawImage(image, 0, 0);
                return context.getImageData(0, 0, image.width, image.height).data;
            };
            const [first, second] = [await pixels(a), await pixels(b)];
            let changed = 0;
            for (let i = 0; i < first.length; i += 4)
                if (Math.abs(first[i] - second[i]) + Math.abs(first[i + 1] - second[i + 1]) + Math.abs(first[i + 2] - second[i + 2]) > 45) changed++;
            return changed / (first.length / 4);
        }, [before.toString('base64'), after.toString('base64')] as const);
    }
    /** Whether the bench is seen from the documented opening camera: its cream top then fills places that show sky in the front view. */
    async opensAngled(): Promise<boolean> {
        const opening = new Camera(), top = ([[2, -1], [3, -3], [4, 0], [5, -2], [6, 1], [0, -3], [6, -3]] as const).map(([x, z]) => opening.screen([x, -0.42, z]));
        const cream = (await this.colours(top)).filter(([red, green, blue]) => red > 235 && green > 230 && blue > 190 && blue < red);
        return cream.length >= 5;
    }
    /** Whether the level picker has its light, enabled Build colour; it is greyed out while a machine runs. */
    async isBuilding(): Promise<boolean> {
        const [red, , blue] = await this.samplePixels(await this.look({ x: 800, y: 40, width: 4, height: 4 }));
        return red > 200 && red > blue;
    }

    /** After an edit the player must still be building. A bench that fell into a dead Run is stopped, as a player would. */
    private async settleEdit(action: string): Promise<void> {
        await this.wait(200);
        await this.checkStatus(action);
        for (let attempt = 0; !await this.isBuilding(); attempt++) {
            if (attempt === 0) this.faults.push({ after: action, line: 'The bench left Build after an edit.' });
            if (attempt === 4) throw new Error(`The bench did not return to Build after: ${action}.`);
            await this.click(688, 836);
            await this.wait(700);
        }
    }

    static screen(x: number, y: number): readonly [number, number] { return [720 + pixelsPerMetre * x, 450 - pixelsPerMetre * (y - 3.6)]; }
    /** Where the player sees a part's centre in the current view. */
    spot(placed: Placed): ScreenPoint { return placed.seen ?? (this.camera === null ? Player.screen(placed.x, placed.y) : this.camera.screen(centre(placed))); }
    /** Clicks a part where it is seen. The front view picks only on the working depth, so the player goes there first. */
    private async clickPart(placed: Placed): Promise<void> {
        if (this.camera === null) await this.depth(placed.z ?? 0);
        await this.click(...this.spot(placed));
    }

    async openMenu(): Promise<void> { await this.click(1392, 46); }
    /** Opens the menu's fine controls and chooses the front view, where a screen point is a bench X and height. */
    async frontView(): Promise<void> {
        await this.openMenu();
        await this.wheel(1200, 500, 6);
        await this.click(1056, 734);
        await this.wheel(1200, 560, 9);
        await this.click(1056, 558);
        await this.wait(700);
        this.camera = null;
        await this.key('Escape');
    }
    /** A menu button in the panel's top part: Save, Load, Pause, Resume, Step. */
    async menuTop(button: 'Save' | 'Load' | 'Pause' | 'Resume' | 'Step'): Promise<string> {
        const at = { Save: [1056, 161], Load: [1100, 161], Pause: [1068, 247], Resume: [1142, 247], Step: [1212, 247] } as const;
        await this.openMenu();
        await this.wheel(1200, 560, -9);
        await this.click(at[button][0], at[button][1]);
        await this.wait(600);
        const line = await this.checkStatus(button);
        // Load closes the menu by itself; Escape closes it after the others and does no harm here.
        await this.key('Escape');
        return line;
    }

    private partNamed(id: string): ShippedPart {
        const part = this.parts.find(candidate => candidate.Metadata.Id === id);
        if (part === undefined) throw new Error(`No shipped part is called ${id}.`);
        return part;
    }
    /** Scrolls the free-play palette to a part's row and picks it up. */
    async pickFromPalette(id: string): Promise<void> {
        const part = this.partNamed(id);
        const shown = this.lesson === null ? this.parts : this.parts.filter(candidate => this.lesson?.has(candidate.Metadata.Id));
        if (!shown.includes(part)) throw new Error(`This lesson does not offer ${id}.`);
        const headings = [...new Set(shown.map(candidate => candidate.Metadata.Category))];
        const row = 47 + 51 * shown.indexOf(part) + 25 * headings.indexOf(part.Metadata.Category);
        if (this.lesson !== null) { await this.key('Escape'); await this.click(130, 132 + row); return; }
        const height = 732, notch = 3 * height / 8;
        const end = 47 + 51 * (this.parts.length - 1) + 25 * (categories.length - 1) + 22 - height;
        await this.key('Escape');
        await this.wheel(130, 400, -8);
        const notches = Math.max(0, Math.ceil((row - height + 30) / notch));
        await this.wheel(130, 400, notches);
        await this.click(130, 132 + row - Math.min(notches * notch, end));
    }

    async place(id: string, x: number, y: number, settings: Readonly<Record<string, number>> = {}): Promise<Placed> {
        if (this.camera !== null && ontoBench) return await this.placeAt(id, [x, y, 0], settings);
        const part = this.partNamed(id);
        await this.pickFromPalette(id);
        const [screenX, screenY] = Player.screen(x, y);
        await this.page.mouse.move(screenX, screenY, { steps: 3 }); await this.wait(120);
        await this.click(screenX, screenY);
        await this.settleEdit(`placing ${part.Metadata.DisplayName}`);
        const placed: Placed = { part, x, y, z: this.layer, settings:new Map(part.Metadata.Parameters.map(parameter => [parameter.Key, parameter.Default])) };
        await this.select(placed);
        if (Object.keys(settings).length > 0) await this.configure(placed, settings);
        return placed;
    }

    /** The display names a player cannot find while scrolling the free-play palette from top to bottom. */
    async missingFromPalette(): Promise<readonly string[]> {
        await this.key('Escape');
        await this.wheel(130, 400, -8);
        const rows: string[] = [];
        for (let page = 0; page < 5; page++) {
            rows.push(...(await this.read({ x: 24, y: 94, width: 225, height: 782 })).map(line => plain(line.text)));
            await this.wheel(130, 400, 2);
        }
        // A long name is cut off at the palette's edge, and an icon can be read as a letter or two before the name.
        const shows = (name: string) => rows.some(row => (row.endsWith(name) && row.length <= name.length + 2) ||nearly(row, name) || (name.length > 15 && row.includes(name.slice(0, 12))));
        return this.parts.map(part => part.Metadata.DisplayName).filter(name => !shows(plain(name)));
    }

    /** The dark box that belongs to a name: a number's field or a list of choices, on the right of the name or under it. */
    private async boxOf(label: Seen): Promise<Region> {
        const dark = ([red, green, blue]: readonly number[]) => red > 80 && red < 145 && Math.abs(red - green) < 18 && Math.abs(green - blue) < 24;
        const line = Math.round(label.y), left = Math.round(label.left), right = Math.round(label.right);
        // Looks along a row just inside the box's upper edge, above the number in it, and returns the longest dark stretch.
        const along = async (y: number, from: number, to: number): Promise<{ x: number; y: number; width: number } | null> => {
            const row = (await this.colours(Array.from({ length: to - from }, (_, index) => [from + index, y] as const))).map(dark);
            let best = { x: 0, y, width: 0 };
            for (let start = 0; start < row.length; start++) {
                let end = start; while (end < row.length && row[end]) end++;
                if (end - start > best.width) best = { x: from + start, y, width: end - start };
                start = end;
            }
            return best.width >= 40 ? best : null;
        };
        const beside = await along(line - 9, right, right + 260);
        const seen = beside !== null && beside.x - right < 40 ? beside : await along(line + 17, left - 4, left + 230);
        if (seen === null) { await this.shot('no-field'); throw new Error(`Cannot see a field beside or under "${label.text}".`); }
        const column = (await this.colours(Array.from({ length: 81 }, (_, index) => [seen.x + 2, seen.y - 40 + index] as const))).map(dark);
        let top = 40, bottom = 40; while (top > 0 && column[top - 1]) top--; while (bottom < 80 && column[bottom + 1]) bottom++;
        return { x: seen.x, y: seen.y - 40 + top, width: seen.width, height: bottom - top + 1 };
    }
    /** Whether the text caret stands in a field: a light upright line, much taller than any digit. */
    private async holdsCaret(box: Region): Promise<boolean> {
        const width = Math.floor(box.width) - 2, height = Math.floor(box.height);
        const light = (await this.colours(Array.from({ length: width * height }, (_, index) => [box.x + 1 + Math.floor(index / height), box.y + index % height] as const)))
            .map(colour => colour.every(channel => channel > 150)); // the field is near 110; in a small window the thin caret is blurred
        for (let column = 0; column < width; column++) {
            let run = 0;
            for (let row = 0; row < height; row++) { run = light[column * height + row] ? run + 1 : 0; if (run >= 16) return true; }
        }
        return false;
    }
    /** Replaces the number in the field that belongs to a name. No key is pressed before the caret is seen in that field: anywhere
     *  else Backspace deletes the chosen part. */
    private async fill(label: Seen, value: number): Promise<void> {
        const box = await this.boxOf(label);
        // The game also draws a grey outline around the field in use. In a small window its caret is too thin to be seen, the outline is not.
        const rows = [4, 3, 2, 1], above = async () => await this.colours(rows.flatMap(up => Array.from({ length: 20 }, (_, index) => [box.x + box.width * (index + 1) / 21, box.y - up] as const)));
        const unused = await above();
        const outlined = async (): Promise<boolean> => {
            const now = await above(); return rows.some((_, row) => now.slice(row * 20, row * 20 + 20).every((colour, index) => unused[row * 20 + index][0] - colour[0] > 15));
        };
        await this.click(box.x + box.width / 2, box.y + box.height / 2);
        for (let look = 1; !await this.holdsCaret(box) && !await outlined(); look++) {
            if (look === 5) { await this.shot('no-caret'); throw new Error(`The field of "${label.text}" did not take the caret; nothing was typed.`); }
            await this.wait(200);
        }
        await this.key('End');
        for (let i = 0; i < 14; i++) await this.page.keyboard.press('Backspace', { delay: 15 });
        await this.page.keyboard.type(String(value), { delay: 40 });
    }

    /** Types the working depth into the menu's Depth field: the front view picks and places parts only on that layer. */
    async depth(metres: number): Promise<void> {
        if (metres === this.layer) return;
        await this.openMenu();
        await this.fill(await this.find('Depth', { x: 1020, y: 94, width: 390, height: 782 }, line => plain(line.text) === 'depth'), metres);
        await this.key('Enter');
        await this.openMenu();
        this.layer = metres;
    }

    /** Clicks a part and checks that the dock names it. */
    async select(placed: Placed): Promise<void> {
        await this.key('Escape');
        await this.clickPart(placed);
        // The dock's title starts left of the palette icons, so a palette row of the same name is not taken for it.
        await this.find(placed.part.Metadata.DisplayName, dock, line => line.left < 47);
    }

    /** Picks the target's socket. Some parts show their sockets as pictures, stacked in port order just above the dock's last row. */
    private async chooseSocket(source: Placed, output: string, target: Placed, input: string): Promise<void> {
        const domain = source.part.Ports.find(port => port.Id === output)?.Domain;
        const offered = target.part.Ports.filter(port => port.Domain === domain && port.Direction !== 'Output');
        const index = offered.findIndex(port => port.Id === input);
        if (index < 0) throw new Error(`${target.part.Metadata.Id} has no ${input} socket for ${output}.`);
        if (offered[index].Presentation.GlyphPath === null) await this.clickText(`${output} to ${input}`);
        else { await this.wait(300); await this.click(134, 730 - 56 * (offered.length - 1 - index)); }
    }

    async connect(source: Placed, output: string, target: Placed, input: string): Promise<void> {
        const action = `connecting ${source.part.Metadata.Id} ${output} to ${target.part.Metadata.Id} ${input}`;
        for (let attempt = 1; ; attempt++) {
            try {
                await this.select(source);
                await this.clickText(`Connect ${output}`);
                await this.clickPart(target);
                await this.chooseSocket(source, output, target, input);
                break;
            } catch (error) {
                // A bench that died halfway is recorded as a fault and stopped; the player then starts the connection again.
                if (attempt === 3 || await this.isBuilding()) throw error;
                await this.settleEdit(action);
            }
        }
        await this.settleEdit(action);
        const line = await this.checkStatus(action);
        if (!/connected|choose a part|drag to slide/i.test(line)) throw new Error(`After ${action} the game said: ${line}`);
    }

    /** Opens Configure, types numbers into their fields or picks choices from their lists, and applies them. */
    async configure(placed: Placed, settings: Readonly<Record<string, number>>): Promise<void> {
        const name = placed.part.Metadata.DisplayName;
        await this.clickText('Configure');
        for (const [key, value] of Object.entries(settings)) {
            const parameter = placed.part.Metadata.Parameters.find(candidate => candidate.Key === key);
            if (parameter === undefined) throw new Error(`${placed.part.Metadata.Id} has no setting ${key}.`);
            if (parameter.Options.length > 0) {
                const current = placed.settings.get(key) ?? parameter.Default;
                if (current === value) continue;
                const box = await this.boxOf(await this.find(key, dock));
                await this.click(box.x + box.width / 2, box.y + box.height / 2);
                await this.wait(350);
                await this.clickText(parameter.Options[value], { x: 24, y: 94, width: 600, height: 800 });
            } else {
                await this.fill(await this.find(key, dock), value);
            }
            placed.settings.set(key, value);
        }
        await this.clickText('Apply parameters');
        await this.settleEdit(`changing the settings of ${name}`);
    }

    async remove(placed: Placed): Promise<void> {
        await this.select(placed);
        await this.key('Delete');
        await this.settleEdit(`removing ${placed.part.Metadata.DisplayName}`);
    }
    /** Drags a part to another place on the bench; the returned part is where the player dropped it. */
    async move(placed: Placed, x: number, y: number): Promise<Placed> {
        await this.key('Escape');
        await this.drag(Player.screen(placed.x, placed.y), Player.screen(x, y));
        await this.settleEdit(`dragging ${placed.part.Metadata.DisplayName}`);
        return { ...placed, x, y };
    }

    /** The menu's camera buttons are icons in rows below the word Camera: step turns, zoom, Reset camera. */
    private async cameraButton(x: number, below: number): Promise<void> {
        await this.openMenu();
        await this.wheel(1200, 560, -9);
        const heading = await this.find('Camera', { x: 1020, y: 94, width: 390, height: 680 });
        await this.click(x, heading.y + below);
        await this.wait(300);
        await this.key('Escape');
    }
    /** Chooses Reset camera, which shows the bench in the angled 3D view. */
    async angledView(): Promise<void> { await this.cameraButton(1056, 150); this.camera = new Camera(); }
    private angled(): Camera {
        if (this.camera === null) throw new Error('The player is in the front view.');
        return this.camera;
    }
    async stepTurn(direction: 1 | -1): Promise<void> { const camera = this.angled(); await this.cameraButton(direction > 0 ? 1100 : 1056, 42); camera.step(direction); }
    /** Right-drags over the bench to look from another side; from the front view this also leaves it. */
    async lookAround(right: number, down: number): Promise<void> {
        await this.page.mouse.move(860, 300); await this.wait(60);
        await this.page.mouse.down({ button: 'right' }); await this.wait(60);
        await this.page.mouse.move(860 + right, 300 + down, { steps: 10 }); await this.wait(60);
        await this.page.mouse.up({ button: 'right' }); await this.wait(200);
        if (this.camera === null) { this.camera = new Camera(); this.camera.azimuth = this.camera.elevation = 0; }
        for (let step = 0; step < 10; step++) this.camera.drag(right / 10, down / 10);
    }
    async zoom(notches: number): Promise<void> { const camera = this.angled(); await this.wheel(640, 400, notches); camera.zoom(notches); }

    /** Places a part in the angled view: clicks where it first stands and then moves it up or down with the green arrow. */
    async placeAt(id: string, at: Point, settings: Readonly<Record<string, number>> = {}): Promise<Placed> {
        const part = this.partNamed(id);
        await this.pickFromPalette(id);
        const [x, y] = this.angled().screen([at[0], ontoBench ? benchTop : 3, at[2]]);
        await this.page.mouse.move(x, y, { steps: 3 }); await this.wait(120);
        await this.click(x, y);
        await this.settleEdit(`placing ${part.Metadata.DisplayName}`);
        const first = ontoBench ? await this.standing(part.Metadata.DisplayName, at[0], at[2]) : { x: at[0], y: 3 };
        let placed: Placed = { part, x: first.x, y: first.y, z: at[2], settings: new Map(part.Metadata.Parameters.map(parameter => [parameter.Key, parameter.Default])) };
        if (Math.abs(at[1] - first.y) > 0.05) placed = await this.pull(placed, 1, at[1]);
        if (Math.abs(at[0] - first.x) > 0.05) placed = await this.pull(placed, 0, at[0]);
        await this.select(placed);
        if (Object.keys(settings).length > 0) await this.configure(placed, settings);
        return placed;
    }
    /** How high the part just put on the bench stands, read from its arrows: they are equally long, and only at the right height do the
     *  three tips on the screen say so. */
    private async standing(name: string, x: number, z: number): Promise<{ readonly x: number; readonly y: number }> {
        await this.handles('arrows');
        for (const aside of [0, 0.1, -0.1, 0.2, -0.2, 0.3, -0.3, 0.4, -0.4, 0.5, -0.5]) {
            const y = await this.standingHeight(x + aside, z); if (y === null) continue;
            if (aside !== 0) console.log(`ASIDE|${name}|the game put it ${aside} m beside the place pointed at`);
            return { x: x + aside, y };
        }
        await this.shot('no-height'); throw new Error(`Cannot tell how high ${name} stands; it is not where the player pointed.`);
    }
    private async standingHeight(x: number, z: number): Promise<number | null> {
        const axes = [0, 1, 2] as const, camera = this.angled(), heights = Array.from({ length: 150 }, (_, index) => benchTop + index * 0.02), reaches = Array.from({ length: 120 }, (_, index) => 0.7 + index * 0.02);
        const seen = await this.colours(heights.flatMap(y => axes.flatMap(axis => reaches.map(reach => camera.screen(along([x, y, z], axis, reach))))));
        let best = { height: 0, spread: Infinity };
        for (const [row, height] of heights.entries()) {
            const tips = axes.map(axis => {
                const from = (row * 3 + axis) * reaches.length;
                return seen.slice(from, from + reaches.length).findLastIndex(colour => isHandle(colour, axis));
            });
            const spread = Math.max(...tips) - Math.min(...tips);
            if (tips.every(tip => tip >= 0) && spread < best.spread) best = { height, spread };
        }
        return best.spread > 4 ? null : best.height;
    }
    /** The box around the part that one picture of the bench shows and the other does not, without its shadow and guide lines; null when there is none. */
    private async changedBox(before: Buffer, after: Buffer): Promise<Region | null> {
        const { cell, across, filled } = await this.eye.evaluate(async ([a, b]) => {
            const pixels = async (data: string) => {
                const image = new Image(); image.src = `data:image/png;base64,${data}`; await image.decode();
                const context = new OffscreenCanvas(image.width, image.height).getContext('2d');
                if (context === null) throw new Error('No 2D canvas to compare pictures.');
                context.drawImage(image, 0, 0);
                return context.getImageData(0, 0, image.width, image.height);
            };
            const [first, second] = [await pixels(a), await pixels(b)], cell = 6, across = Math.ceil(first.width / cell), changed = new Uint32Array(across * Math.ceil(first.height / cell));
            for (let i = 0; i < first.data.length; i += 4) {
                const [red, green, blue] = second.data.subarray(i, i + 3);
                if (Math.abs(first.data[i] - red) + Math.abs(first.data[i + 1] - green) + Math.abs(first.data[i + 2] - blue) <= 45) continue;
                // The part's shadow on the bench is one flat tan.
                if (Math.abs(red - 198) < 18 && Math.abs(green - 172) < 18 && Math.abs(blue - 113) < 22) continue;
                changed[Math.floor(i / 4 / first.width / cell) * across + Math.floor(i / 4 % first.width / cell)]++;
            }
            // Dashed guide lines fill little of a cell.
            return { cell, across, filled: [...changed].map(count => count >= 12) };
        }, [before.toString('base64'), after.toString('base64')] as const);
        const part = largestPatch(filled, across);
        if (part.length === 0) return null;
        const columns = part.map(at => at % across), rows = part.map(at => Math.floor(at / across));
        const left = Math.min(...columns), top = Math.min(...rows);
        return { x: bench.x + left * cell, y: bench.y + top * cell, width: (Math.max(...columns) - left + 1) * cell, height: (Math.max(...rows) - top + 1) * cell };
    }
    /** Picks a part and clicks once at a place on the screen, as a new player does. Returns where the part is then seen, or null when
     *  the click put nothing down, with what the preview showed and what the game said. */
    async putDown(id: string, [x, y]: ScreenPoint): Promise<PutDown> {
        const away = async () => { await this.page.mouse.move(1424, 110); await this.wait(250); };
        await this.key('Escape'); await away();
        const before = await this.look();
        await this.pickFromPalette(id);
        await this.page.mouse.move(x, y, { steps: 4 }); await this.wait(300);
        const preview = await this.changedBox(before, await this.look());
        await this.click(x, y); await this.wait(300);
        const said = await this.checkStatus(`clicking with ${id} at ${Math.round(x)}, ${Math.round(y)}`);
        await this.key('Escape'); await away();
        return { preview, seen: await this.changedBox(before, await this.look()), said };
    }

    /** Presses the dock's arrows or rings button. Its row ends the parts panel, which is only as tall as a lesson's few parts need. */
    private async handles(kind: 'arrows' | 'rings'): Promise<void> {
        const rows = Array.from({ length: 260 }, (_, index) => 890 - 3 * index);
        const colours = await this.colours(rows.map(y => [34, y] as const));
        const bottom = rows[colours.findIndex(([red, green, blue]) => red > 238 && green > 238 && blue > 222)];
        if (bottom === undefined) throw new Error('Cannot see the parts panel.');
        await this.click(kind === 'arrows' ? 64 : 108, bottom - 34);
    }
    /** The length of the selected part's arrows and the radius of its rings in metres, measured on the picture along an arrow. */
    private async handleReach(placed: Placed): Promise<number> {
        await this.handles('arrows');
        const reaches = Array.from({ length: 120 }, (_, index) => 0.7 + index * 0.02);
        for (const axis of [1, 0, 2] as const) {
            const seen = await this.colours(reaches.map(reach => this.angled().screen(along(centre(placed), axis, reach))));
            const tip = seen.findLastIndex(colour => isHandle(colour, axis));
            if (tip >= 0) return reaches[tip] - 0.15;
        }
        throw new Error(`Cannot see the arrows of ${placed.part.Metadata.DisplayName}.`);
    }
    /** Drags one arrow until the part stands at this X, height or Z. Shift keeps it on the 0.1 m grid. */
    async pull(placed: Placed, axis: Axis, to: number): Promise<Placed> {
        await this.select(placed);
        const camera = this.angled(), from = centre(placed), reach = await this.handleReach(placed);
        await this.page.keyboard.down('Shift');
        await this.drag(camera.screen(along(from, axis, reach)), camera.screen(along(from, axis, reach + to - from[axis])));
        await this.page.keyboard.up('Shift');
        await this.settleEdit(`pulling an arrow of ${placed.part.Metadata.DisplayName}`);
        return { ...placed, ...(axis === 0 ? { x: to } : axis === 1 ? { y: to } : { z: to }) };
    }
    /** Drags one ring's ball round by this many degrees about a bench axis; Shift snaps when the angle is a multiple of 15. */
    async turn(placed: Placed, axis: Axis, degrees: number): Promise<void> {
        await this.select(placed);
        const camera = this.angled(), reach = await this.handleReach(placed), start = [0.6, 2.2, 3.8][axis];
        const [first, second] = ([[1, 2], [2, 0], [0, 1]] as const)[axis];
        const ring = (angle: number) => camera.screen(along(along(centre(placed), first, reach * Math.cos(angle)), second, reach * Math.sin(angle)));
        const snaps = degrees % 15 === 0, steps = Math.max(8, Math.ceil(Math.abs(degrees) / 5));
        await this.handles('rings');
        await this.page.mouse.move(...ring(start)); await this.wait(60);
        if (snaps) await this.page.keyboard.down('Shift');
        await this.page.mouse.down(); await this.wait(80);
        for (let i = 1; i <= steps; i++) await this.page.mouse.move(...ring(start + degrees * Math.PI / 180 * i / steps));
        await this.wait(80); await this.page.mouse.up(); await this.wait(300);
        if (snaps) await this.page.keyboard.up('Shift');
        await this.settleEdit(`turning ${placed.part.Metadata.DisplayName}`);
    }

    async undo(): Promise<void> {
        await this.key('Escape');
        await this.click(744, 836);
        await this.settleEdit('Undo');
    }

    /** Turns a part in the front view with the menu's 5 degree Tilt buttons; positive is anticlockwise. */
    async tilt(placed: Placed, degrees: number): Promise<void> {
        await this.select(placed);
        await this.openMenu();
        for (let i = 0; i < Math.abs(degrees) / 5; i++) {
            await this.click(degrees > 0 ? 1159 : 1114, 414);
            if (await this.isBuilding()) continue;
            await this.settleEdit(`tilting ${placed.part.Metadata.DisplayName}`);
            await this.select(placed);
            await this.openMenu();
        }
        await this.openMenu();
        await this.settleEdit(`tilting ${placed.part.Metadata.DisplayName}`);
    }

    async run(): Promise<void> {
        await this.key('Escape');
        await this.click(688, 836);
        for (let i = 0; i < 20 && await this.isBuilding(); i++) await this.wait(100);
        await this.checkStatus('Run');
        if (await this.isBuilding()) throw new Error('Run did not start.');
    }
    async reset(): Promise<void> {
        await this.click(688, 836);
        for (let i = 0; i < 30 && !await this.isBuilding(); i++) await this.wait(100);
        await this.checkStatus('Reset');
        if (!await this.isBuilding()) throw new Error('Reset did not return to Build.');
        await this.wait(300);
    }

    async chooseLevel(title: string): Promise<void> {
        await this.click(700, 46);
        await this.wait(400);
        await this.clickText(title, { x: 545, y: 68, width: 350, height: 470 });
        await this.wait(1200);
        this.lesson = title === 'Free workshop' ? null : offered(title);
        // The Free workshop opens in the angled view, a lesson in the front view.
        this.camera = this.lesson === null ? new Camera() : null;
        await this.settleEdit(`choosing the level ${title}`);
    }
    /** A part the lesson put on the bench itself, at the place the player sees it. */
    existing(id: string, x: number, y: number, z = 0): Placed { return { part: this.partNamed(id), x, y, z, settings: new Map() }; }
    /** Watches a running lesson until the game says it is solved. */
    async watchForSolved(seconds: number): Promise<boolean> {
        for (const end = Date.now() + seconds * 1000; Date.now() < end; await this.wait(300))
            if ((await this.read({ x: 545, y: 0, width: 760, height: 130 })).some(line => /solved/i.test(line.text))) return true;
        return false;
    }

    /** Frames the page draws in a second, as Chrome reports them. */
    async framesPerSecond(milliseconds = 2000): Promise<number> {
        return await this.page.evaluate(duration => new Promise<number>(resolve => {
            const start = performance.now(); let frames = 0;
            const tick = (now: number) => { if (now - start >= duration) resolve(frames * 1000 / (now - start)); else { frames++; requestAnimationFrame(tick); } };
            requestAnimationFrame(tick);
        }), milliseconds);
    }
}
