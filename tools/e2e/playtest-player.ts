// A person playing Curious Contraptions in Chrome: pointer, wheel and keyboard on the visible controls only, judged from what the
// screen shows. No storage edit or test-only address. Three things are no player's: framesPerSecond runs a small script in the page that
// counts its animation frames, hardReload asks Chrome's debug port for Shift+Reload, whose shortcut cannot be typed here, and filmRun
// has Chrome hand over the pictures that it draws.
// macOS text recognition reads the canvas text, so the player finds buttons by their label and reads the status line after every
// action. The game logs a stopped tick to the console too, but only the status line says that a Run goes on.
import { execFile } from 'node:child_process';
import { appendFileSync, mkdtempSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { chromium } from 'playwright';
import type { BrowserContext, Page } from 'playwright';
import { RunWords, changedShare, connectionFault, missingNames, mostChanged, nearly, plain, runWords, saysFault, saysNoRun } from '../runtime/playtest-judgement.ts';
import type { Fault, MeantEnd, Watched } from '../runtime/playtest-judgement.ts';
import { fieldIn, fieldNamesIn, hasField, listIn, listOf, numberIn, readJson, textIn } from './json-fields.ts';
import { lastOf } from './last-of.ts';
import { Axis, viewOf } from './playtest-camera.ts';
import type { Edges, Point, ScreenPoint, View } from './playtest-camera.ts';
import { clipOf, wholeFrames } from './playtest-clip.ts';
import type { Frame } from './playtest-clip.ts';

/** What a program writes, once it has ended well. */
function outputOf(program: string, args: readonly string[], timeout: number): Promise<string> {
    const { promise, resolve, reject } = Promise.withResolvers<string>();
    execFile(program, args, { timeout }, (error, stdout) => { if (error === null) resolve(stdout); else reject(error); });
    return promise;
}

/** The groups of the parts list, in its order, by the names the bundle writes. */
enum Category { Motion = 'Motion', Goals = 'Goals', Power = 'Power', Control = 'Control', Structure = 'Structure' }
const categories = Object.values(Category);
/** Whether a lesson of the shipped list can be played yet. */
enum Availability { Planned = 'Planned', Playable = 'Playable' }
/** The member of a closed set that a shipped file names; any other text is refused. */
function member<T extends string>(set: readonly T[], text: string, owner: string): T {
    const found = set.find(one => one === text);
    if (found === undefined) throw new Error(`${owner} has the unknown value ${text}; known are ${set.join(', ')}.`);
    return found;
}

export interface ShippedPart { readonly id: string; readonly name: string; readonly category: Category; readonly order: number }

function shippedPart(element: unknown): ShippedPart {
    const part = fieldIn(element, 'Metadata'), id = textIn(part, 'Id');
    return { id, name: textIn(part, 'DisplayName'), category: member(categories, textIn(part, 'Category'), id), order: numberIn(part, 'PaletteOrder') };
}
/** Every shipped part in palette order, from the element bundle the build writes. */
export function shippedParts(repository: URL): readonly ShippedPart[] {
    return listIn(readJson(new URL('./elements/elements.bundle.json', repository)), 'Elements').map(element => shippedPart(element))
        .toSorted((a, b) => categories.indexOf(a.category) - categories.indexOf(b.category) || a.order - b.order);
}

/** A lesson of the shipped list. Some name themselves and count their parts by id, others do both in entries of their own. */
interface ShippedLesson { readonly title: string; readonly availability: Availability; readonly offers: readonly string[] }
function shippedLesson(lesson: unknown): ShippedLesson {
    const title = textIn(hasField(lesson, 'title') ? lesson : fieldIn(lesson, 'presentation'), 'title'), inventory = fieldIn(lesson, 'inventory');
    return {
        title, availability: member(Object.values(Availability), textIn(lesson, 'availability'), title),
        offers: Array.isArray(inventory) ? listOf(inventory, 'inventory').map(entry => textIn(entry, 'part')) : fieldNamesIn(inventory, 'inventory'),
    };
}
const shippedLessons = listOf(readJson('../../content/puzzles.json'), 'puzzles.json').map(lesson => shippedLesson(lesson));
/** The names of the lessons that can be played; the page's list leaves out the planned ones. */
export const lessonTitles: readonly string[] = shippedLessons.filter(lesson => lesson.availability === Availability.Playable).map(lesson => lesson.title);

/** The part ids the named lesson's palette offers, from the shipped lesson list. */
function offered(title: string): ReadonlySet<string> {
    const lesson = shippedLessons.find(one => one.title === title);
    if (lesson === undefined) throw new Error(`No shipped lesson is called ${title}.`);
    return new Set(lesson.offers);
}

export interface Region { readonly x: number; readonly y: number; readonly width: number; readonly height: number }
/** Text on the screen: its left edge, centre and right edge in page pixels. */
export interface Seen { readonly text: string; readonly left: number; readonly x: number; readonly y: number; readonly right: number }
/** A part and its middle, as the player placed it. Only a Player makes one, and a copy with another place is none: a press beside the
 *  middle is a PointOf, which says what it means. */
class Placed {
    readonly part: ShippedPart;
    private readonly middle: Point;
    constructor(part: ShippedPart, middle: Point) { this.part = part; this.middle = middle; }
    get at(): Point { return this.middle; }
}
export type { Placed };
/** The place of one of a part's points, and what the game must say when a connection reaches it. */
export interface PointOf { readonly part: ShippedPart; readonly at: Point; readonly meant: MeantEnd }
/** A clip and its still picture, by their names in the report's folder, and the largest fraction of the bench's picture that changed. */
export interface Clip { readonly clip: string; readonly still: string; readonly seconds: number; readonly changed: number }

/** The tools at the top of the page, by the key that takes each. */
export enum ConnectionTool { Rope = '1', Power = '2', Signal = '3', Belt = '4' }
/** The menu's buttons for the machine as a whole, by their words. */
export enum MenuButton { Save = 'Save', Load = 'Load', StartAgain = 'Start again', ResetCamera = 'Reset camera' }
/** What to drag a chosen part by, by the panel's button that shows it. */
enum Handles { Arrows = 'Move', Rings = 'Turn' }
/** What the button that starts a Run says. */
enum RunButton { Run = 'run', BackToBuilding = 'backtobuilding' }

/** The size of the page in pixels. */
const viewport = { width: 1440, height: 900 };
/** How long a load or the preparing of a Run may take (ms): the whole game is some 54 MB, on a slow connection many minutes. */
const stallGuard = 900_000;
/** The height of the bench top (m). */
const benchTop = -0.46;
/** The parts list, or the panel of the chosen part in its place. */
const dock: Region = { x: 16, y: 74, width: 250, height: 812 };
const statusLine: Region = { x: 282, y: 840, width: 1142, height: 54 };
const menuPanel: Region = { x: 1030, y: 74, width: 394, height: 704 };
/** The row with Run and Undo (ui/PageLayout.cs), between the bench and the status line. */
const buttonRow: Region = { x: 282, y: 786, width: 1142, height: 52 };
/** That row and the status line: recognition can read a very flat picture upside down, "Undo" as "opun". */
const buttonsAndStatus: Region = { ...buttonRow, height: 108 };
/** Inside the clock of a Run, right of Undo. While the player builds only the sky is there, and Undo never reaches it. */
const runClock: Region = { x: 1040, y: 802, width: 54, height: 20 };
/** In the sky below the bench's left corner, where no part, strand or button can lie under the pointer. */
const clearOfBench: ScreenPoint = [300, 740];
const bench: Region = { x: 300, y: 80, width: 1130, height: 720 };
/** Where the bench top can show: right of the parts list and above the buttons. */
const aroundBench: Region = { x: 290, y: 66, width: 1140, height: 700 };
/** Where movement is looked for: above the line "Running slowly", which comes and goes during a Run (PlaceSlowRun in ui/WorkshopPage.cs). */
const filmedBench: Region = { ...aroundBench, height: 680 };
/** The cream of the bench top; the page's buttons are a little darker in green. */
const isBenchTop = (red: number, green: number, blue: number): boolean => red > 252 && green > 250 && blue > 222 && blue < 242;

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

const axes = [Axis.X, Axis.Y, Axis.Z] as const;
/** The colours of the arrows and rings: red along X, green upwards, blue along Z. */
const handleColours: Readonly<Record<Axis, readonly number[]>> = { [Axis.X]: [222, 112, 88], [Axis.Y]: [98, 170, 120], [Axis.Z]: [91, 156, 219] };
/** The arrows are drawn in one flat colour each; a looser match also takes the foot of a Signal lamp for the green one. */
const isHandle = (colour: readonly number[], axis: Axis): boolean => colour.every((channel, index) => Math.abs(channel - handleColours[axis][index]) < 12);
/** The two axes that a ring about each axis lies along. */
const ringPlane: Readonly<Record<Axis, readonly [Axis, Axis]>> = { [Axis.X]: [Axis.Y, Axis.Z], [Axis.Y]: [Axis.Z, Axis.X], [Axis.Z]: [Axis.X, Axis.Y] };
/** The distances from a part's middle at which the tip of an arrow is looked for (m). */
const reaches = Array.from({ length: 120 }, (_, index) => 0.7 + index * 0.02);

const along = ([x, y, z]: Point, axis: Axis, metres: number): Point =>
    [x + (axis === Axis.X ? metres : 0), y + (axis === Axis.Y ? metres : 0), z + (axis === Axis.Z ? metres : 0)];

/** The balls on the three rings as a loaded page draws them (radians). */
const firstBalls = (): Record<Axis, number> => ({ [Axis.X]: 0.6, [Axis.Y]: 2.2, [Axis.Z]: 3.8 });

export class Player implements Watched {
    readonly page: Page;
    readonly consoleProblems: string[] = [];
    readonly faults: Fault[] = [];
    private readonly context: BrowserContext;
    private readonly eye: Page;
    private readonly parts: readonly ShippedPart[];
    private readonly output: string;
    /** The part ids a lesson's short palette offers; null in free play, which offers every part and scrolls. */
    private lesson: ReadonlySet<string> | null = null;
    /** A ball stays where it was let go, also for the next part, until the page is loaded anew. */
    private balls = firstBalls();
    /** The view as last measured; null when the bench does not show at the documented angle. */
    private view: View | null = null;
    private readonly scratch = mkdtempSync(path.join(tmpdir(), 'playtest-'));

    private constructor(context: BrowserContext, page: Page, eye: Page, parts: readonly ShippedPart[], output: string) {
        this.context = context; this.page = page; this.eye = eye; this.parts = parts; this.output = output;
        // Everything the page writes to its console is kept beside the pictures; only errors and warnings count as problems.
        const keep = (line: string): void => { appendFileSync(path.join(output, 'console.log'), `${new Date().toISOString()} ${line}\n`); };
        keep('page opened'); page.on('console', message => { keep(`[${message.type()}] ${message.text()}`); }); page.on('pageerror', error => { keep(`[page error] ${error.message}`); });
        page.on('console', message => { if (message.type() === 'error' || message.type() === 'warning') this.consoleProblems.push(`[${message.type()}] ${message.text()}`); });
        page.on('pageerror', error => this.consoleProblems.push(`[page error] ${error.message}`));
        page.on('requestfailed', request => this.consoleProblems.push(`[request failed] ${request.url()} ${request.failure()?.errorText ?? ''}`));
    }

    /** Opens the game in the given profile folder: an empty folder is a first visit, the same folder again a return visit. */
    static async open(address: string, profile: string, parts: readonly ShippedPart[], output: string): Promise<Player> {
        const context = await chromium.launchPersistentContext(profile, {
            channel: 'chrome', headless: true, viewport,
            args: ['--disable-backgrounding-occluded-windows', '--disable-renderer-backgrounding'],
        });
        const eye = await context.newPage();
        const page = await context.newPage();
        const player = new Player(context, page, eye, parts, output);
        try { await page.goto(address); await player.waitUntilLoaded(); }
        catch (error) { await player.shot('did-not-load'); await context.close(); throw error; }
        return player;
    }

    private async waitUntilLoaded(): Promise<void> {
        await this.page.locator('#status').waitFor({ state: 'detached', timeout: stallGuard });
        this.balls = firstBalls();
        await this.wait(800);
        await this.measureView();
    }
    async reload(): Promise<void> { await this.page.reload(); await this.waitUntilLoaded(); }
    /** Shift+Reload: Chrome fetches everything again. */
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
    private async drag(from: ScreenPoint, to: ScreenPoint): Promise<void> {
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
        const picture = path.join(this.output, `${name}.png`);
        await this.page.screenshot({ path: picture });
        return picture;
    }
    look(region: Region = bench): Promise<Buffer> { return this.page.screenshot({ clip: region }); }

    /** The text a player can read in a region of the screen. */
    async read(region: Region): Promise<readonly Seen[]> {
        const picture = path.join(this.scratch, 'seen.png');
        writeFileSync(picture, await this.look(region));
        const lines = await outputOf('/usr/bin/osascript', ['-l', 'JavaScript', '-e', recognise, picture], 60_000);
        return listOf(JSON.parse(lines), 'the text that was recognised').map(line => {
            const left = numberIn(line, 'left'), width = numberIn(line, 'width');
            return {
                text: textIn(line, 'text'), left: region.x + left * region.width, x: region.x + (left + width / 2) * region.width,
                y: region.y + (1 - numberIn(line, 'bottom') - numberIn(line, 'height') / 2) * region.height, right: region.x + (left + width) * region.width,
            };
        });
    }
    private async findText(label: string, region: Region, admits: (line: Seen) => boolean = () => true): Promise<Seen> {
        const wanted = plain(label);
        let seen: readonly Seen[] = [];
        // Recognition can drop a short word from a tall picture, so after a look at the whole region come its lower and upper parts.
        const half = region.height / 2;
        const looks = [region, { ...region, y: region.y + half, height: half }, { ...region, height: Math.min(half, 130), width: Math.min(region.width, 230) }, region];
        for (const look of looks) {
            seen = (await this.read(look)).filter(line => admits(line));
            const found = seen.find(line => plain(line.text) === wanted) ?? seen.find(line => nearly(plain(line.text), wanted))
                ?? seen.findLast(line => plain(line.text).startsWith(wanted))
                // An icon beside a label can be read as a letter or two before it.
                ?? seen.find(line => plain(line.text).endsWith(wanted) && plain(line.text).length <= wanted.length + 2)
                // The list of lessons shows "10. A gentle turn", with a mark before the number.
                ?? seen.find(line => plain(line.text.replace(/^.{1,8}?\. /u, '')) === wanted);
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
        const found = await this.findText(label, region);
        await this.click(found.x, found.y);
    }

    private async readStatus(): Promise<string> { return (await this.read(statusLine)).map(seen => seen.text).join(' '); }
    /** Reads the status line after an action, and records a fault line with the action that caused it. */
    async checkStatus(action: string): Promise<string> {
        const line = await this.readStatus();
        if (saysFault(line)) this.faults.push({ after: action, line });
        return line;
    }
    /** During a Run only a sentence that belongs to a Run is right; any other text, and none, is a fault. */
    async checkRun(action: string): Promise<string> {
        let line = '';
        for (let look = 0; look < 3; look++) {
            line = await this.readStatus();
            if (runWords(line) !== RunWords.Unknown) return line;
            await this.wait(300);
        }
        this.faults.push({ after: action, line: line === '' ? '(nothing that could be read)' : line });
        return line;
    }

    /** The colours of a picture's pixels, four numbers each, by rows; of a picture of the whole page, a region can be taken. */
    private async pixels(picture: Buffer, region?: Region): Promise<{ readonly width: number; readonly data: Buffer }> {
        const { width, data } = await this.eye.evaluate(async ({ source, part }) => {
            // The browser tells a PNG picture from the JPEG frame of a clip by itself.
            const image = new Image(); image.src = `data:image/*;base64,${source}`; await image.decode();
            const { x, y, width: across, height: down } = part ?? { x: 0, y: 0, width: image.width, height: image.height };
            const context = new OffscreenCanvas(across, down).getContext('2d');
            if (context === null) throw new Error('No 2D canvas to read a picture.');
            context.drawImage(image, -x, -y);
            const bytes = new Blob([context.getImageData(0, 0, across, down).data]);
            const read = await new Promise<string>((resolve, reject) => {
                const reader = new FileReader(); reader.onerror = () => { reject(new Error('The picture could not be read.')); };
                reader.onload = () => {
                    if (typeof reader.result === 'string') resolve(reader.result);
                    else reject(new Error('The picture was not read as text.'));
                };
                reader.readAsDataURL(bytes);
            });
            return { width: across, data: read.slice(read.indexOf(',') + 1) };
        }, { source: picture.toString('base64'), part: region });
        return { width, data: Buffer.from(data, 'base64') };
    }
    /** The colours the player sees at points of the page. */
    private async colours(points: readonly ScreenPoint[]): Promise<readonly (readonly number[])[]> {
        const { width, data } = await this.pixels(await this.page.screenshot());
        return points.map(([x, y]) => {
            const from = (Math.round(y) * width + Math.round(x)) * 4;
            // A point beside the page has no colour that belongs to a part.
            return x < 0 || x >= width - 0.5 || y < 0 || from + 3 >= data.length ? [0, 0, 0] : [...data.subarray(from, from + 3)];
        });
    }
    /** Finds the bench top on the picture. The page moves its view only on a load, a change of level and Reset camera. */
    private async measureView(): Promise<void> {
        const { width, data } = await this.pixels(await this.look(aroundBench));
        let seen: Edges = { left: width, right: 0, top: Infinity, bottom: 0 }, inRow = 0;
        for (let i = 0; i < data.length; i += 4) {
            const x = i / 4 % width, y = Math.floor(i / 4 / width);
            if (x === 0) inRow = 0;
            inRow = isBenchTop(data[i], data[i + 1], data[i + 2]) ? inRow + 1 : 0;
            // Three such dots side by side are bench; one alone is the edge of something else.
            if (inRow >= 3) seen = { left: Math.min(seen.left, x - 2), right: Math.max(seen.right, x), top: Math.min(seen.top, y), bottom: y };
        }
        const { x, y } = aroundBench;
        this.view = viewOf({ left: x + seen.left, right: x + seen.right, top: y + seen.top, bottom: y + seen.bottom });
    }
    private onScreen(at: Point): ScreenPoint {
        if (this.view === null) throw new Error('The bench does not show at the angle that this player knows.');
        return this.view(at);
    }
    /** The fraction of pixels that visibly differ between two pictures of one region. */
    async difference(before: Buffer, after: Buffer): Promise<number> {
        const { data: first } = await this.pixels(before), { data: second } = await this.pixels(after);
        return changedShare(first, second);
    }

    /** Starts a Run and films it from just before its start, and keeps the clip and a still of it beside the other pictures. It only
     *  observes the page. */
    async filmRun(name: string): Promise<Clip> {
        const clip = `${name}.mp4`, still = `${name}.jpg`, taken: Frame[] = [];
        await this.page.screencast.start({ size: viewport, onFrame: ({ data, timestamp }) => { taken.push({ data, timestamp }); } });
        try { await this.run(); await this.wait(5000); } finally { await this.page.screencast.stop(); }
        const frames = await wholeFrames(this.eye, taken, viewport);
        const seen = async (index: number, region: Region): Promise<Uint8Array> => (await this.pixels(frames[index].data, region)).data;
        const { index, changed } = await mostChanged({ count: frames.length, clock: at => seen(at, runClock), bench: at => seen(at, filmedBench) });
        const film = await clipOf(this.eye, frames, viewport);
        writeFileSync(path.join(this.output, clip), film);
        writeFileSync(path.join(this.output, still), frames[index].data);
        return { clip, still, seconds: (lastOf(frames).timestamp - frames[0].timestamp) / 1000, changed };
    }
    /** The button that starts a Run or ends it, found by its word. */
    private async runButton(): Promise<{ readonly says: RunButton; readonly at: ScreenPoint }> {
        let seen: readonly Seen[] = [];
        for (let look = 0; look < 8; look++) {
            seen = await this.read(buttonRow);
            for (const line of seen) {
                // The button's icon can be read as a letter or two before its word.
                const read = line.text.toLowerCase().replaceAll(/[^a-z]/gu, '');
                const says = Object.values(RunButton).find(word => read.endsWith(word) && read.length <= word.length + 2);
                if (says !== undefined) return { says, at: [line.x, line.y] };
            }
            await this.wait(250);
        }
        await this.shot('no-run-button');
        throw new Error(`Cannot see Run or Back to building; the button row shows: ${seen.map(line => line.text).join(' | ')}`);
    }
    /** Whether the page offers Run, as it does in a lesson and in the Free workshop while the player builds. */
    async isBuilding(): Promise<boolean> { return (await this.runButton()).says === RunButton.Run; }
    private async pressRunButton(): Promise<void> { await this.click(...(await this.runButton()).at); }

    /** After an edit the player must still be building. A bench that fell into a dead Run is stopped, as a player would. */
    private async settleEdit(action: string): Promise<void> {
        await this.wait(200);
        await this.checkStatus(action);
        for (let attempt = 0; !await this.isBuilding(); attempt++) {
            if (attempt === 0) this.faults.push({ after: action, line: 'The bench left Build after an edit.' });
            if (attempt === 4) throw new Error(`The bench did not return to Build after: ${action}.`);
            await this.pressRunButton();
            await this.wait(700);
        }
    }

    /** Where the player sees a part's centre, or one of its points. */
    spot(placed: Placed | PointOf): ScreenPoint { return this.onScreen(placed.at); }
    private async clickPart(placed: Placed | PointOf): Promise<void> { await this.click(...this.spot(placed)); }

    /** Turns the wheel over the bench to see its middle from nearer, and takes the pointer off the bench. Until Reset camera the player
     *  then knows no place on the bench, so build first. */
    async lookCloser(notches: number): Promise<void> {
        const { x, y, width, height } = bench;
        await this.key('Escape');
        await this.wheel(x + width / 2, y + height / 2, -notches);
        this.view = null;
        await this.page.mouse.move(x + width / 2, 34); await this.wait(300);
    }

    /** Opens the menu, or shuts it when it is open. */
    private async openMenu(): Promise<void> { await this.clickText('Menu', { x: 1328, y: 8, width: 104, height: 54 }); }
    async menuTop(button: MenuButton): Promise<string> {
        await this.openMenu();
        await this.wheel(1250, 560, -15); await this.wait(250);
        await this.clickText(button, menuPanel);
        await this.wait(600);
        const line = await this.checkStatus(button);
        // Load closes the menu by itself; the others leave it open.
        if ((await this.read({ ...menuPanel, height: 46 })).some(seen => /workshop/iu.test(seen.text))) await this.openMenu();
        if (button === MenuButton.ResetCamera) { await this.wait(300); await this.measureView(); }
        return line;
    }

    private partNamed(id: string): ShippedPart {
        const part = this.parts.find(candidate => candidate.id === id);
        if (part === undefined) throw new Error(`No shipped part is called ${id}.`);
        return part;
    }
    /** Scrolls the free-play palette to a part's row and picks it up. */
    private async pickFromPalette(part: ShippedPart): Promise<void> {
        const shown = this.lesson === null ? this.parts : this.parts.filter(candidate => this.lesson?.has(candidate.id));
        if (!shown.includes(part)) throw new Error(`This lesson does not offer ${part.id}.`);
        const headings = [...new Set(shown.map(candidate => candidate.category))];
        const place = (one: ShippedPart): number => 130 + 52 * shown.indexOf(one) + 18 * headings.indexOf(one.category);
        const row = place(part);
        await this.key('Escape');
        if (this.lesson !== null) { await this.click(120, row); return; }
        const notch = 294.75, end = place(lastOf(shown)) - 846;
        await this.wheel(120, 400, -12);
        const notches = Math.max(0, Math.ceil((row - 840) / notch));
        await this.wheel(120, 400, notches); await this.wait(150);
        await this.click(120, row - Math.min(notches * notch, end));
    }

    /** The display names a player cannot find while scrolling the free-play palette from top to bottom. */
    async missingFromPalette(): Promise<readonly string[]> {
        await this.key('Escape');
        await this.wheel(130, 400, -8);
        const list: Region = { x: 24, y: 94, width: 225, height: 782 }, rows: string[] = [];
        // The list ends where another turn of the wheel shows nothing new; no list of parts is 30 pages long.
        let before: Buffer = Buffer.alloc(0), shown = await this.look(list);
        for (let page = 0; page < 30 && !shown.equals(before); page++) {
            rows.push(...(await this.read(list)).map(line => line.text));
            await this.wheel(130, 400, 2); await this.wait(400);
            [before, shown] = [shown, await this.look(list)];
        }
        return missingNames(rows, this.parts.map(part => part.name));
    }

    /** Clicks a part and checks that the dock names it. */
    async select(placed: Placed): Promise<void> {
        await this.key('Escape');
        await this.clickPart(placed);
        // The dock's title starts left of the palette icons, so a palette row of the same name is not taken for it.
        await this.findText(placed.part.name, dock, line => line.left < 47);
    }

    /** Takes a tool from the top of the page by its key, then clicks the part where the connection starts, any Pulley that a rope runs
     *  over, and the part where it ends. After a click the pointer leaves the bench: while it rests on a strand, the page names that one in
     *  place of its answer (ui/WorkshopButtonWords.cs). Taking the tool has put away what was said of an earlier connection. */
    async connect(tool: ConnectionTool, ...stops: readonly (Placed | PointOf)[]): Promise<void> {
        const action = `connecting ${stops.map(stop => stop.part.id).join(' to ')}`;
        await this.key('Escape'); await this.key('Escape');
        await this.key(tool);
        for (const stop of stops) { await this.clickPart(stop); await this.page.mouse.move(...clearOfBench); await this.wait(300); }
        const line = await this.checkStatus(action);
        await this.key('Escape'); await this.key('Escape');
        await this.settleEdit(action);
        // Of a rope over a Pulley the line names the two ends.
        const from = stops[0], to = lastOf(stops);
        const fault = connectionFault(line, [from.part.name, to.part.name], stops.flatMap(stop => 'meant' in stop ? stop.meant : []));
        if (fault !== undefined) throw new Error(`After ${action} ${fault}`);
    }

    async remove(placed: Placed): Promise<void> {
        await this.select(placed);
        await this.key('Delete');
        await this.settleEdit(`removing ${placed.part.name}`);
    }

    /** Places a part on the bench's middle line, where a click puts it. */
    async stand(id: string, x: number): Promise<Placed> {
        const part = this.partNamed(id);
        await this.pickFromPalette(part);
        const [right, down] = this.onScreen([x, benchTop, 0]);
        await this.page.mouse.move(right, down, { steps: 3 }); await this.wait(120);
        await this.click(right, down);
        await this.settleEdit(`placing ${part.name}`);
        return new Placed(part, await this.standing(part.name, x));
    }
    /** Places a part on the bench's middle line at a height: where a click puts it, and then up or down with the green arrow. */
    async place(id: string, x: number, y: number): Promise<Placed> {
        const wanted: Point = [x, y, 0];
        let placed = await this.stand(id, x);
        for (const axis of [Axis.Y, Axis.X, Axis.Z]) {
            if (Math.abs(wanted[axis] - placed.at[axis]) > 0.05) placed = await this.pull(placed, axis, wanted[axis]);
        }
        await this.select(placed);
        return placed;
    }
    /** Where the part just put on the bench stands, read from its arrows: they are equally long, and only at the right height do the
     *  three tips on the screen say so. */
    private async standing(name: string, x: number): Promise<Point> {
        await this.handles(Handles.Arrows);
        const steps = [0.1, -0.1, 0.2, -0.2, 0.3, -0.3, 0.4, -0.4, 0.5, -0.5];
        for (const [right, front] of [[0, 0], ...steps.map(step => [step, 0]), ...steps.map(step => [0, step])]) {
            const y = await this.standingHeight(x + right, front); if (y === null) continue;
            if (right !== 0 || front !== 0) console.log(`ASIDE|${name}|the game put it ${right} m to the right and ${front} m to the front of the place pointed at`);
            return [x + right, y, front];
        }
        await this.shot('no-height'); throw new Error(`Cannot tell how high ${name} stands; it is not where the player pointed.`);
    }
    private async standingHeight(x: number, z: number): Promise<number | null> {
        const heights = Array.from({ length: 150 }, (_, index) => benchTop + index * 0.02);
        const seen = await this.colours(heights.flatMap(y => axes.flatMap(axis => reaches.map(reach => this.onScreen(along([x, y, z], axis, reach))))));
        let best = { height: 0, spread: Infinity };
        for (const [row, height] of heights.entries()) {
            const tips = axes.map(axis => {
                const from = (row * axes.length + axis) * reaches.length;
                return seen.slice(from, from + reaches.length).findLastIndex(colour => isHandle(colour, axis));
            });
            const spread = Math.max(...tips) - Math.min(...tips);
            if (tips.every(tip => tip >= 0) && spread < best.spread) best = { height, spread };
        }
        return best.spread > 4 ? null : best.height;
    }

    /** Presses Move or Turn. A description may begin with the same word ("Turn its wheel with a belt"), so a longer line is not the button. */
    private async handles(kind: Handles): Promise<void> {
        const { x, y } = await this.findText(kind, dock, line => plain(line.text).length <= kind.length + 2);
        await this.click(x, y); await this.wait(200);
    }
    /** The length of the selected part's arrows and the radius of its rings in metres, measured on the picture along an arrow. */
    private async handleReach(placed: Placed): Promise<number> {
        await this.handles(Handles.Arrows);
        for (const axis of [Axis.Y, Axis.X, Axis.Z]) {
            const seen = await this.colours(reaches.map(reach => this.onScreen(along(placed.at, axis, reach))));
            const tip = seen.findLastIndex(colour => isHandle(colour, axis));
            if (tip !== -1) return reaches[tip] - 0.15;
        }
        throw new Error(`Cannot see the arrows of ${placed.part.name}.`);
    }
    /** Drags one arrow until the part stands at this X, height or Z. Shift keeps it on the 0.1 m grid. */
    async pull(placed: Placed, axis: Axis, to: number): Promise<Placed> {
        await this.select(placed);
        const reach = await this.handleReach(placed), far = to - placed.at[axis];
        await this.page.keyboard.down('Shift');
        await this.drag(this.onScreen(along(placed.at, axis, reach)), this.onScreen(along(placed.at, axis, reach + far)));
        await this.page.keyboard.up('Shift');
        await this.settleEdit(`pulling an arrow of ${placed.part.name}`);
        return new Placed(placed.part, along(placed.at, axis, far));
    }
    /** Opens a part's Settings and types a number into the field under its caption, such as "Mass (0.25 to 8 kg)". */
    async setNumber(placed: Placed, caption: string, value: number): Promise<void> {
        await this.select(placed);
        await this.clickText('Settings'); await this.wait(300);
        const words = plain(caption), { y } = await this.findText(caption, dock, line => plain(line.text).startsWith(words) && line.text.includes('('));
        await this.click(dock.x + dock.width / 2, y + 36);
        await this.key('ControlOrMeta+A');
        await this.page.keyboard.type(String(value), { delay: 80 });
        await this.key('Enter');
        await this.settleEdit(`setting ${caption} of ${placed.part.name}`);
    }
    /** Drags one ring's ball round by this many degrees about a bench axis; Shift snaps when the angle is a multiple of 15. */
    async turn(placed: Placed, axis: Axis, degrees: number): Promise<void> {
        await this.select(placed);
        const reach = await this.handleReach(placed), start = this.balls[axis], [first, second] = ringPlane[axis];
        const ring = (angle: number): ScreenPoint => this.onScreen(along(along(placed.at, first, reach * Math.cos(angle)), second, reach * Math.sin(angle)));
        const snaps = degrees % 15 === 0, steps = Math.max(8, Math.ceil(Math.abs(degrees) / 5));
        await this.handles(Handles.Rings);
        await this.page.mouse.move(...ring(start)); await this.wait(60);
        if (snaps) await this.page.keyboard.down('Shift');
        await this.page.mouse.down(); await this.wait(80);
        for (let i = 1; i <= steps; i++) await this.page.mouse.move(...ring(start + degrees * Math.PI / 180 * i / steps));
        await this.wait(80); await this.page.mouse.up(); await this.wait(300);
        if (snaps) await this.page.keyboard.up('Shift');
        this.balls[axis] = start + degrees * Math.PI / 180;
        await this.settleEdit(`turning ${placed.part.name}`);
    }

    async undo(): Promise<void> {
        await this.key('Escape');
        await this.clickText('Undo', buttonsAndStatus);
        await this.settleEdit('Undo');
    }

    /** Presses Run and waits until the status line says that the Run goes on. The button offers the way back from the press on, while a slow
     *  device may still prepare the Run for long. A refused Run puts the button back to Run. */
    async run(): Promise<void> {
        await this.key('Escape');
        await this.pressRunButton();
        for (let i = 0; i < 20 && await this.isBuilding(); i++) await this.wait(100);
        const end = Date.now() + stallGuard;
        for (let line = await this.readStatus(); runWords(line) === RunWords.Unknown; line = await this.readStatus()) {
            if (saysNoRun(line) || await this.isBuilding()) throw new Error(`Run did not start; the game said: ${await this.checkStatus('Run')}`);
            if (Date.now() >= end) throw new Error(`The Run had not begun after ${stallGuard / 1000} s; the game said: ${line}`);
            await this.wait(100);
        }
    }
    async reset(): Promise<void> {
        await this.pressRunButton();
        for (let i = 0; i < 30 && !await this.isBuilding(); i++) await this.wait(100);
        await this.checkStatus('Reset');
        if (!await this.isBuilding()) throw new Error('Reset did not return to Build.');
        await this.wait(300);
    }

    async chooseLevel(title: string): Promise<void> {
        await this.click(356, 34);
        await this.wait(400);
        await this.clickText(title, { x: 236, y: 60, width: 254, height: 445 });
        await this.wait(1200);
        this.lesson = title === 'Free workshop' ? null : offered(title);
        await this.settleEdit(`choosing the level ${title}`);
        await this.measureView();
    }
    /** A part the lesson put on the bench itself, at the place the player sees it. */
    existing(id: string, x: number, y: number): Placed { return new Placed(this.partNamed(id), [x, y, 0]); }
    /** Watches a running lesson until the game says it is solved. */
    async watchForSolved(seconds: number): Promise<boolean> {
        const end = Date.now() + seconds * 1000;
        while (Date.now() < end) {
            if ((await this.read({ x: 490, y: 5, width: 740, height: 56 })).some(line => /solved/iu.test(line.text))) return true;
            await this.wait(300);
        }
        return false;
    }

    /** Frames the page draws a second, counted for two seconds. tsx gives a named function in this script a helper that the page lacks, so it has none. */
    framesPerSecond(): Promise<number> {
        return this.page.evaluate(async duration => {
            const start = performance.now(); let frames = 0, now = start;
            for (; now - start < duration; frames++) now = await new Promise<number>(resolve => { requestAnimationFrame(resolve); });
            return frames * 1000 / (now - start);
        }, 2000);
    }
}
