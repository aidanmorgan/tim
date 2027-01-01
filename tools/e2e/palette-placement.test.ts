// Story 9R.0c: every Free palette part is placeable on the bench through actual UI controls, with no console or worker error,
// and the undelivered Tennis ball and Balloon are absent from the palette.
//
// The Godot palette is drawn on the canvas, so the suite names its rows by position and proves each row's identity from the
// saved construction (the read-only IndexedDB slot the actual Save control writes). The native PalettePlacementTests derive the
// same list from WorkshopInventoryPolicy.Free; this list mirrors its row order, and the two row-identity probes below fail if a
// row is inserted between Springboard and Pipe, where the Tennis ball and Balloon rows used to sit.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import type { ConsoleMessage, Worker } from 'playwright';
import { ToolKind, WorkshopDriver } from './workshop-driver.ts';
import { decodeSavedConstruction, instanceAt } from './workshop-wire.ts';

// Free palette rows in order (engine/gpu/WorkshopInventory.cs). `partId` is the saved-construction wire identity. Springboard has no
// driver tool, so its row is pressed directly at its palette row centre, exactly as cat-062 selects it.
const PALETTE = [
    { title: 'Basketball', tool: ToolKind.Basketball, partId: 'ball' },
    { title: 'Receiver', tool: ToolKind.Receiver, partId: 'basket' },
    { title: 'Impact switch', tool: ToolKind.Switch, partId: 'switch' },
    { title: 'Signal lamp', tool: ToolKind.Lamp, partId: 'lamp' },
    { title: 'Wall', tool: ToolKind.Wall, partId: 'wall' },
    { title: 'Delay', tool: ToolKind.Delay, partId: 'delay' },
    { title: 'Pinball bumper', tool: ToolKind.Bumper, partId: 'bumper' },
    { title: 'Ramp', tool: ToolKind.Ramp, partId: 'ramp' },
    { title: 'Domino', tool: ToolKind.Domino, partId: 'domino' },
    { title: 'Bowling ball', tool: ToolKind.Bowling, partId: 'bowling' },
    { title: 'Battery', tool: ToolKind.Battery, partId: 'battery' },
    { title: 'Springboard', tool: null, partId: 'spring' },
    { title: 'Pipe', tool: ToolKind.Pipe, partId: 'pipe' },
    { title: 'Ball detector', tool: ToolKind.BallDetector, partId: 'ball_detector' },
    { title: 'Pipe bend 45', tool: ToolKind.PipeBend45, partId: 'pipe_bend_45' },
    { title: 'Pipe bend 90', tool: ToolKind.PipeBend90, partId: 'pipe_bend_90' },
    { title: 'Funnel', tool: ToolKind.Funnel, partId: 'funnel' },
    { title: 'Powered gate', tool: ToolKind.PoweredGate, partId: 'powered_gate' },
    { title: 'Pressure plate', tool: ToolKind.PressurePlate, partId: 'pressure_plate' },
    { title: 'Counter', tool: ToolKind.Counter, partId: 'counter' },
    { title: 'Clock', tool: ToolKind.Clock, partId: 'clock' },
    { title: 'State latch', tool: ToolKind.Latch, partId: 'latch' },
] as const satisfies readonly { title: string; tool: ToolKind | null; partId: string }[];

// Wire identities of the undelivered parts (engine/UndeliveredParts.cs): never offered, so never saved.
const UNDELIVERED = ['tennis', 'balloon'] as const;

// Palette geometry in the 1440x900 viewport: 51 px rows, the first row centred at y 155 with the palette at its top, and the last
// row (the State latch) centred at y 841 with the palette scrolled to its end (workshop-driver.ts selectTool).
const ROW_X = 130;
const ROW_PITCH = 51;
const FIRST_ROW_Y = 155;
const LAST_ROW_Y_SCROLLED = 841;
const SPRINGBOARD_ROW = PALETTE.findIndex(row => row.partId === 'spring');
const PIPE_ROW = PALETTE.findIndex(row => row.partId === 'pipe');
const unscrolledRowY = (row: number): number => FIRST_ROW_Y + row * ROW_PITCH;
const scrolledRowY = (row: number): number => LAST_ROW_Y_SCROLLED - (PALETTE.length - 1 - row) * ROW_PITCH;

// The bench point every suite places on (ENGINE-CORE-2a1).
const BENCH = { x: 720, y: 485 } as const;

function savedPartIds(slot: Uint8Array): string[] {
    const construction = decodeSavedConstruction(slot).construction();
    assert.ok(construction, 'The saved slot must hold a construction');
    const ids: string[] = [];
    for (let i = 0; i < construction.instancesLength(); i++) ids.push(instanceAt(construction, i).partId() ?? '');
    return ids;
}

describe('Story 9R.0c: every Free palette part places on the bench; undelivered parts are absent', () => {
    let driver: WorkshopDriver;
    const errors: string[] = [];

    const watchConsole = (source: string) => (message: ConsoleMessage): void => {
        if (message.type() === 'error') errors.push(`${source} console error: ${message.text().slice(0, 400)}`);
    };

    before(async () => {
        driver = await WorkshopDriver.launch();
        // Registered before the first reload, so every later boot, its workers and every placement are observed.
        driver.page.on('console', watchConsole('page'));
        driver.page.on('pageerror', (error: Error) => errors.push(`page error: ${String(error).slice(0, 400)}`));
        driver.page.on('worker', (worker: Worker) => worker.on('console', watchConsole(`worker ${worker.url()}`)));
        driver.context.on('weberror', webError => errors.push(`web error: ${String(webError.error()).slice(0, 400)}`));
    });

    after(async () => {
        await WorkshopDriver.closeAfterSuite(driver);
    });

    // Place the selected palette row on the bench (one Applied Construct), Save through the menu, and return the saved part ids.
    async function placeAndSave(): Promise<string[]> {
        await driver.placeOnCanvas(BENCH.x, BENCH.y);
        const { slot } = await driver.save();
        return savedPartIds(slot);
    }

    async function placesRow(row: typeof PALETTE[number]): Promise<void> {
        await driver.reload();
        const errorsBefore = errors.length;
        await (row.tool === null ? driver.clickAt(ROW_X, unscrolledRowY(SPRINGBOARD_ROW)) : driver.selectTool(row.tool));
        const saved = await placeAndSave();
        assert.deepEqual(saved, [row.partId], `The bench must hold exactly the placed ${row.title}`);
        assert.deepEqual(errors.slice(errorsBefore), [], `Placing ${row.title} must log no console or worker error`);
    }
    for (const row of PALETTE) test(`${row.title} places on the bench with no console or worker error`, { timeout: 120000 }, () => placesRow(row));

    test('Tennis ball and Balloon are absent: the row after Springboard is Pipe', { timeout: 120000 }, async () => {
        await driver.reload();
        const errorsBefore = errors.length;
        // With the palette at its top, the row after Springboard was the Tennis ball before Story 9R.0c.
        await driver.clickAt(ROW_X, unscrolledRowY(SPRINGBOARD_ROW + 1));
        const saved = await placeAndSave();
        assert.deepEqual(saved, ['pipe'], 'The row after Springboard must be Pipe');
        for (const undelivered of UNDELIVERED) assert.ok(!saved.includes(undelivered), `${undelivered} must not be placeable`);
        assert.deepEqual(errors.slice(errorsBefore), [], 'The probe must log no console or worker error');
    });

    test('Tennis ball and Balloon are absent: the row before Pipe is Springboard', { timeout: 120000 }, async () => {
        await driver.reload();
        const errorsBefore = errors.length;
        // selectTool scrolls the palette to its end; the row above Pipe was the Balloon before Story 9R.0c.
        await driver.selectTool(ToolKind.Pipe);
        await driver.clickAt(ROW_X, scrolledRowY(PIPE_ROW - 1));
        const saved = await placeAndSave();
        assert.deepEqual(saved, ['spring'], 'The row before Pipe must be Springboard');
        for (const undelivered of UNDELIVERED) assert.ok(!saved.includes(undelivered), `${undelivered} must not be placeable`);
        assert.deepEqual(errors.slice(errorsBefore), [], 'The probe must log no console or worker error');
    });

    test('the whole run logged no console or worker error', () => {
        assert.deepEqual(errors, []);
    });
});
