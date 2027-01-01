// Pure TypeScript Playwright-driven E2E acceptance suite for Story 9R.5: a Pressure Plate's level ActivationOut lights a Signal lamp,
// held 0.1 s (12 ticks at 120 Hz) after the last qualifying contact. Every bench is built with the actual Workshop UI (palette, canvas
// clicks, the move-gizmo lift, Fine rotate, the contextual Connect rows and the target socket choices). Observation is read-only: the
// committed read of each Pause / Step acknowledgement (per tick, exact), the pose ring, the Animation-worker telemetry, rendered
// pixels, the CCGPU_UI_REJECTION console channel behind the status line, and the IndexedDB save slot.
// Layout (instance ids follow placement order): 1 Powered Gate (720,485, tilted -15°), 2 Basketball upstream, 3 Pressure Plate
// (920,510), 4 Battery (1080,510), 5 Signal lamp (1000,610), then the load. Wires, all through the drawer: Plate ActivationOut → Lamp
// ActivationIn, Plate Supply → Gate PowerIn, Battery Supply → Plate PowerIn.
// 1. Rest and both domains: a Basketball resting on the plate lights the lamp (committed Latched, Animation blend 1, a lit bulb) while
//    the same plate's supplied contact opens the gate and the upstream ball rolls through. Reset matches the snapshot (lamp Slate).
// 2. Leave: a bowling ball lands on the plate tilted 30° and rolls off. Stepped tick by tick, the plate level and the lamp are one value
//    on every tick: lit through n = 11 after the last qualifying tick, dark from n = 12. Reset matches.
// 3. Underweight control: a 0.3 kg Domino leaves the plate Underweight and the lamp dark. Reset matches.
// 4. Bounce: a Basketball dropped about 2 m rebounds off the face (a non-qualifying tick after first contact) yet the lamp stays lit on
//    every tick from first contact. Reset matches.
// 5. Refusals: the plate's ActivationOut to a Counter, a Delay, and the latch's SetIn and ResetIn is refused with "A level output connects
//    only to an input that admits a level."; the latch's own ActivationOut to the Counter gives the identical refusal; no link is stored. Control: the
//    plate's ActivationOut to the lamp is admitted.
// 6. Save / reload / Load preserves the activation_out wire and both supply links exactly; the loaded bench replays (lamp lit).
import assert from 'node:assert/strict';
import { ActivationNodeKind, ActivationPhase, PortRole, WorkshopConnectionDomain } from './.wire/curious-contraptions/wire.ts';
import { createRequire } from 'node:module';
import { after, before, describe, test } from 'node:test';
import type { ConsoleMessage } from 'playwright';
import { isWorkshopConsoleFailure } from '../workshop-console.ts';
import { PartMode, ToolKind, WorkshopDriver } from './workshop-driver.ts';
import type { WorkshopBodyPose } from './workshop-driver.ts';
import { decodeSavedConstruction, authoredState, declaredPorts } from './workshop-wire.ts';
import { assertLoadRestores } from './run-reset-snapshot.ts';
import type { RunResetSnapshot } from './run-reset-snapshot.ts';
import { lastOf } from './last-of.ts';

const requireMcp = createRequire('/opt/homebrew/lib/node_modules/@playwright/mcp/package.json');
const { PNG } = requireMcp('./node_modules/playwright-core/lib/utilsBundle.js');

const HOLD_TICKS = 12n; // ticks(0.1 s, 120 Hz)
const LEVEL_REFUSAL = 'This needs a short signal. That one stays on.';

interface Point { x: number; y: number }
const screen = (x: number, z: number): Point => ({
    x: Math.round(720 + 53.8 * x - 36.8 * z),
    y: Math.round(485 + 17.0 * x + 24.8 * z)
});
const GATE: Point = { x: 720, y: 485 };
const PLATE: Point = { x: 920, y: 510 };
const BATTERY: Point = { x: 1080, y: 510 };
const LAMP: Point = { x: 1000, y: 610 };
// The refusal bench's other targets, clear of the plate and the lamp.
const COUNTER: Point = { x: 450, y: 485 };
const DELAY: Point = { x: 600, y: 420 };
const LATCH: Point = { x: 1100, y: 520 };
// Contextual rows (ui/WorkshopConnections.cs) are bottom-anchored 45 px apart; text target choices stack upward from 735.
const ROW_LAST = 789;
const ROW_SECOND_LAST = 744;
const TEXT_CHOICE: Point = { x: 133, y: 735 };
// Icon-only State Latch socket choices (DESIGN.md Set/Reset latch): raised bar = Set, hollow ring = Reset.
const CHOICE_SET_BAR: Point = { x: 134, y: 673 };
const CHOICE_RESET_RING: Point = { x: 134, y: 730 };
const SIGNAL_BULB_PIXEL: Point = { x: 1000, y: 596 }; // the Signal lamp's bulb on screen (the cat-037 lamp position)
const BLADE_BODY_ID = '4294967810'; // SliderBody(1, 0): (1 << 32) + 256 + 1 * 256 + 2
const UPSTREAM_BALL = '2';
const PLATE_NODE = 3n;
const LAMP_NODE = 5n;
const LAMP_TARGET = '7'; // the lamp's Memory cosmetic: ActivationTarget(lamp node 5) = 5 + 2
// F.6 F-1 (C-Plate): a part placed from the drawer onto the flat plate rests on its face, so the resting Basketball and the Domino
// need no lift. Move-gizmo lifts (about 56 px/m): the bounce ball is lifted about 2 m above its rested pose
// (evidence-9r-5/probe-bounce-native.txt: a 7-tick rebound gap); on the plate tilted 30° placement does not rest the bowling ball, so
// it is lifted from the 3 m placement plane.
const BOUNCE_LIFT_PX = 112;
const BOWLING_LIFT_PX = 12;

enum PlateLoad { Basketball = 'basketball', Bounce = 'bounce', Domino = 'domino', RollOff = 'rolloff' }
interface TickRead { tick: bigint; plate: boolean; lamp: boolean; qualifying: boolean }

/** The saved links as `domain:source.fromRole→target.toRole` (instance ids), sorted. Each saved socket is the endpoint part's
 *  declared-port index; it is read here as the PortRole that part declares at that index. */
function savedLinks(bytes: Uint8Array): string[] {
    const construction = decodeSavedConstruction(bytes).construction()!;
    const links: string[] = [];
    for (let i = 0; i < construction.connectionsLength(); i++) {
        const edge = construction.connections(i)!;
        const fromRole = declaredPorts(construction, edge.source())[edge.fromSocket()];
        const toRole = declaredPorts(construction, edge.target())[edge.toSocket()];
        links.push(`${edge.domain()}:${edge.source()}.${fromRole}→${edge.target()}.${toRole}`);
    }
    return links.toSorted();
}
const ACTIVATION_OUT_WIRE = `${WorkshopConnectionDomain.Activation}:3.${PortRole.ActivationOut}→5.${PortRole.ActivationIn}`;
const BENCH_LINKS = [ACTIVATION_OUT_WIRE, `${WorkshopConnectionDomain.Electrical}:3.${PortRole.Supply}→1.${PortRole.PowerIn}`,
    `${WorkshopConnectionDomain.Electrical}:4.${PortRole.Supply}→3.${PortRole.PowerIn}`].toSorted();

/** The committed activation phase of one node in a snapshot's read. */
function phase(snapshot: RunResetSnapshot, node: bigint): number {
    const activation = snapshot.activations.find(row => row.node === node);
    if (activation === undefined) throw new Error(`no committed activation for node ${node}`);
    return activation.phase;
}
/** The boundary the plate's held level is due to clear; 0 while its load qualifies and while it is released. */
function holdDue(snapshot: RunResetSnapshot): bigint {
    const rows = snapshot.activationMemory.filter(row => row.node === PLATE_NODE);
    assert.equal(rows.length, 1, 'the plate commits one memory row');
    assert.equal(rows[0].kind, ActivationNodeKind.Threshold, 'the plate row is its contact-load threshold');
    return rows[0].dueTick;
}
function tickRead(snapshot: RunResetSnapshot): TickRead {
    const plate = phase(snapshot, PLATE_NODE) === ActivationPhase.Latched;
    return { tick: snapshot.tick, plate, lamp: phase(snapshot, LAMP_NODE) === ActivationPhase.Latched,
        // A qualifying (Loaded) tick commits the level high with no release pending.
        qualifying: plate && holdDue(snapshot) === 0n };
}

interface Rgb { r: number; g: number; b: number }
async function bulbColour(driver: WorkshopDriver, tag: string): Promise<Rgb> {
    await driver.page.screenshot({ path: `.anvil/cat-052-lamp-${tag}.png`, clip: { x: LAMP.x - 60, y: LAMP.y - 70, width: 120, height: 110 } });
    const png = PNG.sync.read(await driver.page.screenshot({ clip: { x: SIGNAL_BULB_PIXEL.x - 2, y: SIGNAL_BULB_PIXEL.y - 2, width: 5, height: 5 } }));
    let r = 0, g = 0, b = 0;
    for (let i = 0; i < png.data.length; i += 4) { r += png.data[i]; g += png.data[i + 1]; b += png.data[i + 2]; }
    const n = png.data.length / 4;
    const colour = { r: Math.round(r / n), g: Math.round(g / n), b: Math.round(b / n) };
    console.log(`[CAT-052-LAMP bulb ${tag}] ${JSON.stringify(colour)}`);
    return colour;
}
const isBulbLit = (c: Rgb): boolean => c.r > 230 && c.g > 210;   // #fff0a5 with #e9b24c emission
const isBulbDark = (c: Rgb): boolean => c.r < 200 && c.g < 200;  // slate #556573 bulb
/** One tick in the printed trace: qualifying, held, or dark. */
function mark(read: TickRead): string {
    if (read.qualifying) return 'Q';
    return read.plate ? 'H' : '.';
}

describe('CAT-052: a Pressure Plate ActivationOut lights a Signal lamp, held 0.1 s (Story 9R.5)', () => {
    let driver: WorkshopDriver;
    const errors: string[] = [];
    const rejections: string[] = [];
    // The committed (dynamic) bodies: the gate blade, the upstream basketball and the load.
    const BENCH = { bodies: 3 };

    before(async () => {
        driver = await WorkshopDriver.launch();
        driver.page.on('console', (msg: ConsoleMessage) => {
            console.log(`[E2E-CONSOLE ${msg.type()}] ${msg.text()}`);
            if (msg.text().includes('CCGPU_UI_REJECTION')) rejections.push(msg.text());
            if (isWorkshopConsoleFailure(msg.type(), msg.text())) errors.push(msg.text());
        });
        driver.page.on('pageerror', (err: Error) => errors.push(err.message));
    });

    after(async () => {
        await driver?.closeAfterSuite();
    });

    async function connect(source: Point, row: number, target: Point, choice: Point, beforeEscape?: () => Promise<void>): Promise<void> {
        await driver.selectPartAt(source.x, source.y);
        await driver.clickAt(133, row);
        await driver.clickAt(target.x, target.y);
        await driver.clickAt(choice.x, choice.y);
        if (beforeEscape) await beforeEscape();
        await driver.page.keyboard.press('Escape');
        await driver.page.waitForTimeout(150);
    }

    /** Places a part from the drawer on the plate and, when `lift` is non-zero, lifts it with the move gizmo. */
    async function placeNewPart(tool: ToolKind.Basketball | ToolKind.Bowling | ToolKind.Domino,lift: number): Promise<void> {
        await driver.selectTool(tool);
        await driver.placeOnCanvas(PLATE.x, PLATE.y);
        if (lift !== 0) {
            await driver.setPartMode(PartMode.Move);
            await driver.liftSelectedPart(lift, PLATE.x, PLATE.y);
        }
        await driver.page.keyboard.press('Escape');
        await driver.page.waitForTimeout(200);
    }

    async function buildLampBench(load: PlateLoad): Promise<RunResetSnapshot> {
        errors.length = 0;
        await driver.reload();
        await driver.selectTool(ToolKind.PoweredGate);
        await driver.placeOnCanvas(GATE.x, GATE.y);
        await driver.selectPartAt(GATE.x, GATE.y);
        await driver.tiltSelectedByFineRotate(-3);
        const ball = screen(-0.08, 0);
        await driver.selectTool(ToolKind.Basketball);
        await driver.placeOnCanvas(ball.x, ball.y);
        await driver.selectTool(ToolKind.PressurePlate);
        await driver.placeOnCanvas(PLATE.x, PLATE.y);
        await driver.selectTool(ToolKind.Battery);
        await driver.placeOnCanvas(BATTERY.x, BATTERY.y);
        await driver.selectTool(ToolKind.Lamp);
        await driver.placeOnCanvas(LAMP.x, LAMP.y);
        // Plate rows: [Connect ActivationOut, Connect Supply] → ActivationOut to ActivationIn on the lamp (single text choice).
        await connect(PLATE, ROW_SECOND_LAST, LAMP, TEXT_CHOICE);
        // Plate rows: [Connect ActivationOut, Connect Supply, Disconnect signal] → Supply to PowerIn on the gate.
        await connect(PLATE, ROW_SECOND_LAST, GATE, TEXT_CHOICE);
        // Battery rows: [Battery settings, Connect Supply] → Supply to PowerIn on the plate.
        await connect(BATTERY, ROW_LAST, PLATE, TEXT_CHOICE);
        if (load === PlateLoad.RollOff) {
            await driver.selectPartAt(PLATE.x, PLATE.y);
            await driver.tiltSelectedByFineRotate(6);
        }
        if (load === PlateLoad.Basketball) await placeNewPart(ToolKind.Basketball, 0);
        else if (load === PlateLoad.Bounce) await placeNewPart(ToolKind.Basketball, BOUNCE_LIFT_PX);
        else if (load === PlateLoad.Domino) await placeNewPart(ToolKind.Domino, 0);
        else await placeNewPart(ToolKind.Bowling, BOWLING_LIFT_PX);
        const s0 = await driver.captureSnapshot(BENCH);
        assert.deepEqual(savedLinks(await driver.readNewestSave()), BENCH_LINKS, 'the drawer stored the three wires');
        assert.deepEqual([phase(s0, PLATE_NODE), phase(s0, LAMP_NODE), holdDue(s0)], [ActivationPhase.Clear, ActivationPhase.Clear, 0n],
            'Build: the plate is released and the lamp Slate');
        return s0;
    }

    async function resetMatches(s0: RunResetSnapshot): Promise<void> {
        await driver.reset();
        const s1 = await driver.expectResetMatches(s0);
        assert.equal(phase(s1, LAMP_NODE), ActivationPhase.Clear, 'Reset: the lamp is Slate');
    }

    /** Run, Pause at once, then Step one tick at a time through the Workshop menu, reading each committed tick until `done`. */
    async function stepTrace(s0: RunResetSnapshot, maxSteps: number, done: (trace: TickRead[]) => boolean): Promise<TickRead[]> {
        await driver.run();
        const trace = [tickRead(await driver.expectRunAdvanced(s0))];
        while (!done(trace)) {
            assert.ok(trace.length <= maxSteps, `the trace ended within ${maxSteps} steps: ${JSON.stringify(trace.slice(-5), (_, v) => typeof v === 'bigint' ? Number(v) : v)}`);
            const next = tickRead(await driver.stepSimulation());
            assert.equal(next.tick, lastOf(trace).tick + 1n, 'each Step commits exactly the next tick');
            trace.push(next);
        }
        console.log(`[CAT-052-LAMP trace] ${trace.map(t => `${t.tick}:${mark(t)}${t.lamp ? '*' : ' '}`).join(' ')}`);
        return trace;
    }

    test('1. Rest and both domains: a resting Basketball lights the lamp while the same plate opens the gate', { timeout: 150000 }, async () => {
        const s0 = await buildLampBench(PlateLoad.Basketball);
        assert.ok(isBulbDark(await bulbColour(driver, 'build')), 'Build: the bulb is Slate');
        await driver.run();
        const started = Date.now();
        const samples: { ball: WorkshopBodyPose; blade?: WorkshopBodyPose }[] = [];
        let previous = '';
        while (Date.now() - started < 3500) {
            const slot = await driver.readLatestPose();
            if (slot && slot.sequence !== previous) {
                previous = slot.sequence;
                const ball = slot.bodies.find(b => b.id === UPSTREAM_BALL);
                if (ball) samples.push({ ball, blade: slot.bodies.find(b => b.id === BLADE_BODY_ID) });
            }
            await driver.page.waitForTimeout(25);
        }
        const paused = await driver.expectRunAdvanced(s0);
        const read = tickRead(paused);
        assert.ok(read.plate && read.lamp && read.qualifying, `the resting ball keeps the plate Loaded and the lamp lit: ${JSON.stringify(read, (_, v) => typeof v === 'bigint' ? Number(v) : v)}`);
        const blend = await driver.readLastAnimationSample(LAMP_TARGET);
        assert.ok(blend && blend.value > 0.99, `the lamp's Memory cosmetic reached lit, got ${blend?.value}`);
        assert.ok(isBulbLit(await bulbColour(driver, 'rest')), 'the bulb renders lit');
        // Both domains: the same plate's supplied contact energised the gate and the upstream ball rolled through it.
        const blades = samples.map(s => s.blade).filter((b): b is WorkshopBodyPose => b !== undefined);
        assert.ok(blades.length > 20 && Math.max(...blades.map(b => b.py)) > 4.2, 'the gate blade retracts open');
        assert.ok(lastOf(samples).ball.px < -0.6, `the upstream ball passes the gate, px=${lastOf(samples).ball.px}`);
        await resetMatches(s0);
        await driver.page.waitForTimeout(400); // the cosmetic eases back over 0.16 s
        assert.ok(isBulbDark(await bulbColour(driver, 'reset')), 'Reset: the bulb is Slate again');
        assert.equal(errors.length, 0, `Zero errors expected, got: ${errors.join('; ')}`);
    });

    test('2. Leave: a ball rolling off a 30° plate darkens the lamp on the 12th tick after its last qualifying tick', { timeout: 600000 }, async () => {
        const s0 = await buildLampBench(PlateLoad.RollOff);
        const lastQualifying = (reads: TickRead[]): bigint | undefined => reads.findLast(t => t.qualifying)?.tick;
        const trace = await stepTrace(s0, 1200, t => {
            const latest = lastQualifying(t);
            return latest !== undefined && lastOf(t).tick >= latest + HOLD_TICKS + 2n;
        });
        const last = lastQualifying(trace)!;
        let held = 0;
        for (const t of trace) {
            assert.equal(t.lamp, t.plate, `tick ${t.tick}: the lamp follows the plate's one level`);
            const qualified = trace.findLast(q => q.qualifying && q.tick <= t.tick)?.tick;
            if (qualified === undefined) { assert.equal(t.plate, false, `tick ${t.tick}: dark before the first contact`); continue; }
            const n = t.tick - qualified;
            assert.equal(t.plate, n <= 11n, `tick ${t.tick}: n = ${n} after the last qualifying tick`);
            if (n > 0n && n <= 11n) held++;
        }
        const at = (n: bigint): TickRead => trace.find(t => t.tick === last + n)!;
        assert.deepEqual([at(11n).lamp, at(12n).lamp, at(13n).lamp], [true, false, false], 'boundary: lit at n = 11, dark at 12 and 13');
        assert.ok(held >= 11, `the level was held after the ball left (${held} ticks)`);
        await resetMatches(s0);
        assert.equal(errors.length, 0, `Zero errors expected, got: ${errors.join('; ')}`);
    });

    test('3. Underweight control: a 0.3 kg Domino leaves the plate Underweight and the lamp dark', { timeout: 150000 }, async () => {
        const s0 = await buildLampBench(PlateLoad.Domino);
        await driver.run(1800);
        const read = tickRead(await driver.expectRunAdvanced(s0));
        assert.deepEqual([read.plate, read.lamp], [false, false], 'the domino never loads the plate');
        assert.equal(holdDue(await driver.stepSimulation()), 0n, 'no release hold is pending');
        const samples = await driver.readAnimationSamplesForTarget(LAMP_TARGET);
        assert.ok(samples.every(s => s.value < 0.01), `the lamp's cosmetic never lights: ${samples.map(s => s.value).join(',')}`);
        assert.ok(isBulbDark(await bulbColour(driver, 'domino')), 'the bulb stays Slate');
        await resetMatches(s0);
        assert.equal(errors.length, 0, `Zero errors expected, got: ${errors.join('; ')}`);
    });

    test('4. Bounce: a Basketball dropped about 2 m rebounds yet keeps the lamp steadily lit from first contact', { timeout: 600000 }, async () => {
        const s0 = await buildLampBench(PlateLoad.Bounce);
        const first = (reads: TickRead[]): bigint | undefined => reads.find(t => t.qualifying)?.tick;
        const trace = await stepTrace(s0, 1200, t => { const f = first(t); return f !== undefined && lastOf(t).tick >= f + 60n; });
        const landed = trace.filter(t => t.tick >= first(trace)!);
        assert.ok(landed.some(t => !t.qualifying), 'control: the ball leaves the face between contacts (it bounces)');
        for (const t of landed) assert.ok(t.lamp && t.plate, `tick ${t.tick}: lit through the bounce`);
        await resetMatches(s0);
        assert.equal(errors.length, 0, `Zero errors expected, got: ${errors.join('; ')}`);
    });

    test('5. Refusals: the plate (and the latch) ActivationOut connects only to an input that admits a level', { timeout: 150000 }, async () => {
        errors.length = 0;
        await driver.reload();
        for (const [tool, at] of [[ToolKind.PressurePlate, PLATE], [ToolKind.Counter, COUNTER], [ToolKind.Delay, DELAY], [ToolKind.Latch, LATCH], [ToolKind.Lamp, LAMP]] as const) {
            await driver.selectTool(tool);
            await driver.placeOnCanvas(at.x, at.y);
        }
        const attempts: [string, Point, Point, Point][] = [
            ['plate → Counter ActivationIn', PLATE, COUNTER, TEXT_CHOICE],
            ['plate → Delay ActivationIn', PLATE, DELAY, TEXT_CHOICE],
            ['plate → latch SetIn', PLATE, LATCH, CHOICE_SET_BAR],
            ['plate → latch ResetIn', PLATE, LATCH, CHOICE_RESET_RING],
            // Regression: the latch's own level output gives the identical refusal.
            ['latch → Counter ActivationIn', LATCH, COUNTER, TEXT_CHOICE],
        ];
        const keepPicture = async (number: number): Promise<void> => { await driver.page.screenshot({ path: `.anvil/cat-052-lamp-refusal-${number}.png` }); };
        for (const [index, [label, source, target, choice]] of attempts.entries()) {
            const earlier = rejections.length;
            // Plate and latch rows (no links yet): [Connect ActivationOut, Connect Supply].
            // The status line (canvas text) shows the refusal until Escape; keep it as a screenshot.
            await connect(source, ROW_SECOND_LAST, target, choice, () => keepPicture(index + 1));
            assert.equal(rejections.length, earlier + 1, `${label}: one refusal reaches the status line`);
            const refusal = rejections.at(-1) ?? '';
            assert.ok(refusal.includes(`WorkshopEditRejectedException: ${LEVEL_REFUSAL}`), `${label}: refused with the level message, got ${refusal.slice(0, 200)}`);
        }
        assert.deepEqual(savedLinks((await driver.save()).slot), [], 'no refused link was stored');
        // Control: the plate's ActivationOut to the lamp is admitted and stored.
        await connect(PLATE, ROW_SECOND_LAST, LAMP, TEXT_CHOICE);
        const { slot } = await driver.save();
        const construction = decodeSavedConstruction(slot).construction()!;
        const ids = new Map<string, bigint>();
        for (let i = 0; i < construction.instancesLength(); i++) ids.set(construction.instances(i)!.partId()!, construction.instances(i)!.id());
        assert.deepEqual(savedLinks(slot),
            [`${WorkshopConnectionDomain.Activation}:${ids.get('pressure_plate')}.${PortRole.ActivationOut}→${ids.get('lamp')}.${PortRole.ActivationIn}`]);
        assert.equal(rejections.length, attempts.length, 'the admitted link raised no refusal');
        assert.equal(errors.length, 0, `Zero errors expected, got: ${errors.join('; ')}`);
    });

    test('6. Save / reload / Load preserves the activation_out wire and replays the lit lamp', { timeout: 150000 }, async () => {
        const s0 = await buildLampBench(PlateLoad.Basketball);
        const initial = await driver.readNewestSave();
        await driver.reload();
        await driver.load();
        const loaded = await driver.captureSnapshot(BENCH);
        assertLoadRestores(s0, loaded);
        const reloaded = await driver.readNewestSave();
        assert.deepEqual(authoredState(reloaded), authoredState(initial), 'the authored state round-trips exactly');
        assert.deepEqual(savedLinks(reloaded), BENCH_LINKS, 'the activation_out wire and both supply links are preserved');
        await driver.run(1500);
        const read = tickRead(await driver.expectRunAdvanced(loaded));
        assert.ok(read.plate && read.lamp, 'the loaded bench lights the lamp');
        await resetMatches(loaded);
        assert.equal(errors.length, 0, `Zero errors expected, got: ${errors.join('; ')}`);
    });
});
