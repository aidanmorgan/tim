// Pure TypeScript Playwright driver for CuriousContraptions Workshop E2E testing.
// Encapsulates browser interaction, canvas placement, UI actions, and pose ring reading via Playwright.
// Waits are condition waits on signals the page already exposes (read-only observation, never control): rendered animation frames,
// the CCGPU command acknowledgement console line, pose-ring publications, the IndexedDB save slot and the CCGOAL_SOLVED console line.
import { createRequire } from 'node:module';
import { raiseCloseFindings, recordCloseFinding } from '../workshop-close-findings.ts';
import type * as Playwright from 'playwright';
import type { Browser, BrowserContext, ConsoleMessage, Page, Worker } from 'playwright';
import { decodeWorkshopResponse, decodeSavedConstruction } from './workshop-wire.ts';
import { CommandKind, CommandOutcome, ResponseKind, SimulationPhase } from './.wire/curious-contraptions/wire.ts';
import type { WorkshopRejection } from './.wire/curious-contraptions/wire.ts';
import { CommandKindNames, CommandOutcomeNames, SimulationPhaseNames, WorkshopRejectionNames } from './.enums/schema-tables.ts';
import { assertRunAdvanced, assertSnapshotEqual, readSnapshot, snapshotFrom } from './run-reset-snapshot.ts';
import type { RunResetSnapshot } from './run-reset-snapshot.ts';

const requireMcp = createRequire('/opt/homebrew/lib/node_modules/@playwright/mcp/package.json');
const { chromium } = requireMcp('playwright') as typeof Playwright;

export interface WorkshopBodyPose {
    /** Lossless decimal UInt64 at the browser observation boundary. */
    id: string;
    px: number;
    py: number;
    pz: number;
    qx: number;
    qy: number;
    qz: number;
    qw: number;
    vx: number;
    vy: number;
    vz: number;
    flags: number;
}

export interface WorkshopPoseSlot {
    sequence: string;
    timestamp: string;
    bodyCount: number;
    bodies: WorkshopBodyPose[];
}

// One 60 Hz animation-worker sample as recorded by workshop-client.js telemetry.
export interface AnimationSampleRecord {
    target: string;
    kind: number;
    ordinal: string;
    property: number;
    value: number;
    timestamp: number;
}

export interface WorkshopDriverOptions {
    viewport?: { width: number; height: number };
}

// Telemetry globals installed by workshop-client.js; read inside page.evaluate only (type-only, erased at runtime).
declare global {
    var WorkshopPoseRing: undefined | {
        hasPoseRing: (id: number) => boolean;
        readLatestPoseSlot: (id: number) => { sequence: bigint; timestamp: bigint; bodies: WorkshopBodyPose[] } | null;
    };
    var WorkshopAnimation: undefined | {
        isAnimationQualified: (id: number) => boolean;
        readAnimationSampleCount: (id: number) => number;
        readLastAnimationSample: (id: number, target: string) => AnimationSampleRecord | null;
        readAllAnimationSamples: (id: number) => AnimationSampleRecord[];
        readAnimationSamplesForTarget: (id: number, target: string) => AnimationSampleRecord[];
    };
}

// The acknowledgement's closed sets are schema enums (schemas/workshop_wire.fbs), emitted as const enums with no runtime value;
// their generated name tables (tools/e2e/.enums/schema-tables.ts, by tools/EnumMirror) decode and name them.

// The commands the Workshop UI issues (members of CommandKind) and the phase each leaves the simulation in when Applied. The
// acknowledgement carries no command kind, so a command is matched by order (a newer command sequence and authority revision than the
// last consumed acknowledgement, exactly one arrival) and by the phase its kind implies.
type UiCommand = CommandKind.Construct | CommandKind.Run | CommandKind.Reset | CommandKind.Pause | CommandKind.Resume | CommandKind.Step | CommandKind.Save;
const PHASE_AFTER: Readonly<Record<UiCommand, SimulationPhase>> = {
    [CommandKind.Construct]: SimulationPhase.Building,
    [CommandKind.Run]: SimulationPhase.Running,
    [CommandKind.Reset]: SimulationPhase.Building,
    [CommandKind.Pause]: SimulationPhase.Paused,
    [CommandKind.Resume]: SimulationPhase.Running,
    [CommandKind.Step]: SimulationPhase.Paused,
    [CommandKind.Save]: SimulationPhase.Building,
};

interface WorkshopAcknowledgement {
    sequence: bigint;
    revision: bigint;
    outcome: CommandOutcome;
    reason: WorkshopRejection;
    phase: SimulationPhase;
}
// One CCGPU line: its decoded acknowledgement with the exact encoded response (the committed read it carries), or the reason it
// could not be decoded (scoped to that line only).
type AcknowledgementEntry = { ack: WorkshopAcknowledgement; bytes: Uint8Array } | { error: string };

/** The bench a Run/Reset snapshot belongs to: the number of bodies its committed read must carry (Story 9R.1, no vacuous pass). */
export interface SnapshotBench { readonly bodies: number }
function nameOf<T extends number>(names: Readonly<Record<T, string>>, value: T): string {
    return Object.hasOwn(names, value) ? names[value] : `#${value}`;
}

// A decoded value is a member of its closed set, typed by the set whose name table it is checked against, or the acknowledgement
// is refused. The table fixes the result's type, so decoding a field with another set's table does not compile:
function member<T extends number>(names: Readonly<Record<T, string>>, value: number, field: string): T {
    if (!Object.hasOwn(names, value)) throw new Error(`unknown ${field} ${value}`);
    return value as T;
}
// @ts-expect-error CommandOutcome's table decodes a CommandOutcome, not a WorkshopRejection.
const mixedTables: (value: number) => WorkshopRejection = value => member(CommandOutcomeNames, value, 'reason');
void mixedTables;

// MachineWorld.LogWorkshop prints "CCGPU <base64>" for every command the Workshop UI issues (Construct for placement, edits, wiring,
// level selection and Load; Run; Reset; Save; Pause; Resume). The bytes are the one codec's size-prefixed WorkshopResponse
// (WorkshopWireFlatBuffers.EncodeResponse), decoded through the generated schema. Unknown values reject at this boundary.
const ACK_PREFIX = 'CCGPU ';
function decodeAcknowledgement(text: string): WorkshopAcknowledgement {
    const bytes = Buffer.from(text.slice(ACK_PREFIX.length), 'base64');
    const res = decodeWorkshopResponse(bytes);
    if (res.kind() !== ResponseKind.Acknowledgement) throw new Error(`response kind ${res.kind()} is not an acknowledgement`);
    const sequence = res.sequence();
    if (sequence === 0n) throw new Error('acknowledgement without a command sequence');
    return {
        sequence,
        revision: res.revision(),
        outcome: member(CommandOutcomeNames, res.outcome(), 'outcome'),
        reason: member(WorkshopRejectionNames, res.reason(), 'rejection'),
        phase: member(SimulationPhaseNames, res.phase(), 'phase'),
    };
}

// Godot reads queued input at the start of each rAF iteration and runs C# await continuations on its process frame, so a few rendered
// frames after an input event (or after an acknowledgement) mean the UI has applied it.
const UI_SETTLE_FRAMES = 3;
const READY_SETTLE_FRAMES = 5;
// Godot drops a key press that is released too soon: probes on the 6.1d bundle showed a zero-length and a two-frame Space press both
// ignored while a machine ran, and a 70 ms hold (the previous driver's value) acknowledged. Nothing observable marks the key as seen
// before release, so the hold stays a fixed input duration.
const KEY_HOLD_MS = 70;
const SCROLL_SETTLE_FRAMES = 30;
// Godot's PopupMenu (the level picker) discards a click that arrives within a fixed engine time threshold after it opens, to avoid
// accidental selection. Nothing observable marks the end of that guard, so the level item is clicked only after this hold.
const PICKER_OPEN_GUARD_MS = 250;
// ui/RotationGizmo.cs keeps one handle angle per ring for the page's lifetime: the Z ring handle starts at 3.8 rad and stays where
// the last rotate drag released it (selection, placement and level changes do not reset it; a page reload does).
const GIZMO_Z_HANDLE_START_RAD = 3.8;
// Free-workshop camera (azimuth 0.6, elevation 0.48, orthographic 65.2 px/m, as cat-014): a world offset (x, y, z) from the
// placement origin (0, 3, 0) projects to the screen offset (53.8 x − 36.8 z, 17.0 x + 24.8 z − 57.9 y) from (720, 485). A Z ring
// lies in the z = 0 plane, so only the x and y terms are needed.
const FREE_VIEW_ORIGIN = { x: 720, y: 485 } as const;
const FREE_VIEW_PX_PER_M = { xx: 53.8, xy: 17.0, up: 57.9 } as const;
// Rotation-ring radius of a stock Wall (RotationGizmo: 0.55 × the artwork bounds diagonal), measured from the projected Z handle.
const WALL_GIZMO_RADIUS_M = 1.97;
const FRAME_TIMEOUT_MS = 10000;
const ACK_TIMEOUT_MS = 15000;
const PUBLICATION_TIMEOUT_MS = 10000;
const CONSTRUCTION_DATABASE = 'curious-contraptions-machines';
const CONSTRUCTION_STORE = 'machines';
/** Where the player's own saves stand (Key in BrowserWorkshopSaveStore.cs). */
const OWN_SAVES = 'saved';

async function bounded<T>(work: Promise<T>, timeoutMs: number, message: string): Promise<T> {
    let timer: ReturnType<typeof setTimeout> | undefined;
    const expired = new Promise<never>((_resolve, reject) => { timer = setTimeout(() => reject(new Error(message)), timeoutMs); });
    try {
        return await Promise.race([work, expired]);
    } finally {
        clearTimeout(timer);
    }
}

// Fixed UI element anchor points in standard 1440x900 viewport
const UI_ANCHORS = {
    palette: {
        basketball: { x: 130, y: 155 },
        receiver: { x: 130, y: 202 },
        switch: { x: 130, y: 249 },
        lamp: { x: 130, y: 296 },
        wall: { x: 130, y: 343 },
        delay: { x: 130, y: 390 },
        bumper: { x: 130, y: 450 },
        domino: { x: 130, y: 562 },
        bowling: { x: 130, y: 612 },
        battery: { x: 130, y: 664 },
        ramp: { x: 130, y: 155 },
        pipe: { x: 100, y: 505 },
        ball_detector: { x: 100, y: 553 },
        pipe_bend_45: { x: 100, y: 600 },
        pipe_bend_90: { x: 100, y: 648 },
        funnel: { x: 100, y: 695 },
        powered_gate: { x: 100, y: 742 },
        pressure_plate: { x: 100, y: 790 },
        counter: { x: 100, y: 838 },
    },
    picker: {
        button: { x: 600, y: 47 },
        first_principles: { x: 600, y: 95 },
        free_workshop: { x: 600, y: 125 },
        delayed_signal: { x: 600, y: 155 },
        domino_effect: { x: 600, y: 172 },
        bumper_sidekick: { x: 600, y: 195 },
        bumper_depth: { x: 600, y: 220 },
        wall_and_bumper: { x: 600, y: 245 },
        clear_pipe: { x: 600, y: 320 },
        gentle_bend: { x: 600, y: 345 },
        quarter_bend: { x: 600, y: 390 },
        joined_pipe: { x: 600, y: 413 },
    },
    menu: {
        button: { x: 1394, y: 46 },
        save: { x: 1056, y: 178 },
        load: { x: 1098, y: 178 },
        pause: { x: 1070, y: 246 },
        resume: { x: 1142, y: 246 },
    },
    dock: {
        // Free workshop lists twelve unlimited rows; the Springboard row shifts the Build dock by51px.
        free_workshop: {
            move: { x: 60, y: 844 },
            rotate: { x: 104, y: 844 },
            resize: { x: 148, y: 844 },
            delete: { x: 192, y: 844 },
        },
        first_principles: {
            move: { x: 40, y: 275 },
            rotate: { x: 72, y: 275 },
            resize: { x: 104, y: 275 },
            delete: { x: 136, y: 275 },
        },
        delayed_signal: {
            move: { x: 40, y: 275 },
            rotate: { x: 72, y: 275 },
            resize: { x: 104, y: 275 },
            delete: { x: 136, y: 275 },
        },
        bumper_sidekick: {
            move: { x: 60, y: 285 }, rotate: { x: 104, y: 285 },
            resize: undefined, delete: { x: 148, y: 285 },
        },
        bumper_depth: {
            move: { x: 60, y: 285 }, rotate: { x: 104, y: 285 },
            resize: undefined, delete: { x: 148, y: 285 },
        },
        wall_and_bumper: {
            move: { x: 60, y: 292 }, rotate: { x: 104, y: 292 },
            resize: { x: 148, y: 292 }, delete: { x: 192, y: 292 },
        },
        domino_effect: {
            move: { x: 40, y: 275 },
            rotate: { x: 72, y: 275 },
            resize: { x: 104, y: 275 },
            delete: { x: 136, y: 275 },
        },
        // Story 9R.7: the pipe is resizable, so a selected pipe's dock shows Resize before Delete (measured in Chrome).
        clear_pipe: {
            move: { x: 60, y: 244 },
            rotate: { x: 104, y: 244 },
            resize: { x: 148, y: 244 },
            delete: { x: 192, y: 244 },
        },
        joined_pipe: {
            move: { x: 60, y: 244 },
            rotate: { x: 104, y: 244 },
            resize: { x: 148, y: 244 },
            delete: { x: 192, y: 244 },
        },
        gentle_bend: {
            move: { x: 60, y: 285 },
            rotate: { x: 104, y: 285 },
            resize: undefined,
            delete: { x: 148, y: 285 },
        },
        quarter_bend: {
            move: { x: 60, y: 285 },
            rotate: { x: 104, y: 285 },
            resize: undefined,
            delete: { x: 148, y: 285 },
        }
    },
    // Each "Connect ActivationOut" / "Disconnect signal" row above the dock pushes the part dock down by one row.
    signalRowHeight: 41,
    // Activation wiring buttons rendered by ui/WorkshopConnections.cs inside the parts panel (Godot canvas).
    connections: {
        // "Connect ActivationOut" row: a locked level part shows no configuration rows above it; a Delay shows its duration row first;
        // a Domino in the ten-row free workshop lists it under the palette.
        connect: {
            locked: { x: 133, y: 236 },
            delay: { x: 133, y: 277 },
            domino: { x: 133, y: 790 },
            detector: { x: 133, y: 792 },
        },
        // "ActivationOut → ActivationIn" choice offered after clicking the target part: the row takes the connect row's place.
        choice: {
            authored: { x: 133, y: 232 },
            free_workshop: { x: 133, y: 736 },
        },
    },
    // "Show hint" lightbulb button inside the objective panel (ui/Workshop.cs ShowHint); the panel height follows the task text.
    hint: {
        first_principles: { x: 1186, y: 260 },
        delayed_signal: { x: 1186, y: 214 },
        domino_effect: { x: 1186, y: 260 },
    },
    // Fine rotate (ui/WorkshopGuidance.cs): the toggle sits at the foot of the Workshop menu; once the menu is scrolled to its end the
    // "Tilt − / +" row (±5° about Z per press) is at a fixed position.
    fineRotate: {
        toggle: { x: 1056, y: 698 },
        scrollAt: { x: 1200, y: 500 },
        tilt: { decrease: { x: 1115, y: 413 }, increase: { x: 1159, y: 413 } },
        // Story 9R.6: "Turn − / +" (±5° about Y) and "Height ↑ / ↓" (±0.5 m) in the same scrolled menu.
        turn: { decrease: { x: 1115, y: 365 }, increase: { x: 1159, y: 365 } },
        height: { up: { x: 1105, y: 509 }, down: { x: 1149, y: 509 } },
    },
    // The "↺ Undo" button beside Run in the bottom action bar.
    undo: { x: 744, y: 836 },
} as const;

// The values of these enums are the keys of UI_ANCHORS. The two below are also the names that the suite catalogue declares
// (tools/E2eRunner/DriverVocabulary.cs); TimingDeclarationTests reads them here.
export enum WorkshopLevel {
    FreeWorkshop = 'free_workshop',
    FirstPrinciples = 'first_principles',
    DelayedSignal = 'delayed_signal',
    DominoEffect = 'domino_effect',
    BumperSidekick = 'bumper_sidekick',
    BumperDepth = 'bumper_depth',
    WallAndBumper = 'wall_and_bumper',
    ClearPipe = 'clear_pipe',
    GentleBend = 'gentle_bend',
    QuarterBend = 'quarter_bend',
    JoinedPipe = 'joined_pipe',
}

export enum ToolKind {
    Basketball = 'basketball',
    Bowling = 'bowling',
    Wall = 'wall',
    Ramp = 'ramp',
    Bumper = 'bumper',
    Switch = 'switch',
    Delay = 'delay',
    Lamp = 'lamp',
    Receiver = 'receiver',
    Domino = 'domino',
    Battery = 'battery',
    Pipe = 'pipe',
    BallDetector = 'ball_detector',
    PipeBend45 = 'pipe_bend_45',
    PipeBend90 = 'pipe_bend_90',
    Funnel = 'funnel',
    PoweredGate = 'powered_gate',
    PressurePlate = 'pressure_plate',
    Counter = 'counter',
    Clock = 'clock',
    Latch = 'latch',
}

/** The keys that the Workshop itself answers, by the name that Playwright gives them. */
export enum HeldKey { Escape = 'Escape', Space = 'Space' }
export enum PartMode { Move = 'move', Rotate = 'rotate', Resize = 'resize', Delete = 'delete' }
export enum Precision { Forgiving = 'forgiving', Balanced = 'balanced', Precise = 'precise' }
/** The selected part's panel, which decides where its Connect button is. */
export enum ConnectPanel { Locked = 'locked', Delay = 'delay', Domino = 'domino', Detector = 'detector' }

// The levels, beside the free workshop, whose palette offers a part. A part without an entry is not restricted.
const LESSONS_OFFERING: Partial<Record<ToolKind, readonly WorkshopLevel[]>> = {
    [ToolKind.Bowling]: [], [ToolKind.Battery]: [], [ToolKind.BallDetector]: [], [ToolKind.Funnel]: [], [ToolKind.PoweredGate]: [], [ToolKind.PressurePlate]: [], [ToolKind.Counter]: [], [ToolKind.Clock]: [], [ToolKind.Latch]: [],
    [ToolKind.Pipe]: [WorkshopLevel.ClearPipe, WorkshopLevel.JoinedPipe],
    [ToolKind.PipeBend45]: [WorkshopLevel.GentleBend],
    [ToolKind.PipeBend90]: [WorkshopLevel.QuarterBend],
};

// Row centres with the free-workshop palette scrolled to its end (51 px rows; the Set/Reset latch is the last row).
const BOTTOM_ROW: Partial<Record<ToolKind, number>> = {
    [ToolKind.Pipe]: 382,
    [ToolKind.BallDetector]: 433,
    [ToolKind.PipeBend45]: 484,
    [ToolKind.PipeBend90]: 535,
    [ToolKind.Funnel]: 586,
    [ToolKind.PoweredGate]: 637,
    [ToolKind.PressurePlate]: 688,
    [ToolKind.Counter]: 739,
    [ToolKind.Clock]: 790,
    [ToolKind.Latch]: 841,
};

// Rows that differ from UI_ANCHORS.palette: an authored inventory has its own first rows.
const FIRST_ROW = { x: 130, y: 155 };
const LEVEL_ROWS: Partial<Record<WorkshopLevel, Partial<Record<ToolKind, { x: number; y: number }>>>> = {
    [WorkshopLevel.FreeWorkshop]: { [ToolKind.Ramp]: { x: 130, y: 511 } }, // Ramp is the appended eighth free-workshop palette row.
    [WorkshopLevel.DelayedSignal]: { [ToolKind.Delay]: FIRST_ROW },
    [WorkshopLevel.DominoEffect]: { [ToolKind.Domino]: FIRST_ROW },
    [WorkshopLevel.BumperSidekick]: { [ToolKind.Bumper]: FIRST_ROW },
    [WorkshopLevel.BumperDepth]: { [ToolKind.Bumper]: FIRST_ROW },
    [WorkshopLevel.WallAndBumper]: { [ToolKind.Wall]: FIRST_ROW, [ToolKind.Bumper]: { x: 130, y: 202 } },
    [WorkshopLevel.ClearPipe]: { [ToolKind.Pipe]: FIRST_ROW },
    [WorkshopLevel.JoinedPipe]: { [ToolKind.Pipe]: FIRST_ROW },
    [WorkshopLevel.GentleBend]: { [ToolKind.PipeBend45]: FIRST_ROW },
    [WorkshopLevel.QuarterBend]: { [ToolKind.PipeBend90]: FIRST_ROW },
};

export class WorkshopDriver {
    readonly browser: Browser;
    readonly context: BrowserContext;
    readonly page: Page;
    /** The runner's own preview (E2E_PREVIEW_URL, required: there is no default port). */
    readonly previewUrl: string;
    currentLevel: WorkshopLevel = WorkshopLevel.FreeWorkshop;
    capturedCount = 0;
    private solvedAtReset: number | undefined; // capturedCount when the last Reset was acknowledged on this page
    private fineRotateOpen = false; // the Fine rotate toggle flips; a page reload or level change rebuilds the menu closed
    private paletteScrolled = false;
    private zRingHandleAngle: number = GIZMO_Z_HANDLE_START_RAD;
    private acknowledgements: AcknowledgementEntry[] = []; // CCGPU lines of the current page, in arrival order
    private lastAcknowledged: WorkshopAcknowledgement | undefined; // the newest acknowledgement a command consumed on this page
    private phase: SimulationPhase = SimulationPhase.Building; // the phase the last consumed acknowledgement reported
    private readonly consoleWaiters = new Set<() => void>();
    /** The last console lines other than per-read CCGPU records, for a diagnosable readiness failure. */
    private readonly recentConsole: string[] = [];

    private constructor(browser: Browser, context: BrowserContext, page: Page, previewUrl: string) {
        this.browser = browser;
        this.context = context;
        this.page = page;
        this.previewUrl = previewUrl;
    }

    static async launch(options: WorkshopDriverOptions = {}): Promise<WorkshopDriver> {
        // One preview URL for every suite, with no default: a suite can never silently hit another agent's stale preview.
        const previewUrl = process.env.E2E_PREVIEW_URL;
        if (!previewUrl) {
            throw new Error('E2E_PREVIEW_URL is required: run suites through tools/E2eRunner (tools/e2e/README.md), ' +
                'or set it to the URL of a preview you started.');
        }
        const viewport = options.viewport ?? { width: 1440, height: 900 };

        // E2E_HEADED=1 opens a visible Chrome window so a run can be watched live; E2E_SLOWMO=<ms> slows each Playwright action.
        const headed = process.env.E2E_HEADED === '1';
        const slowMo = Number(process.env.E2E_SLOWMO ?? 0);
        const browser = await chromium.launch({
            channel: 'chrome',
            headless: !headed,
            slowMo: Number.isFinite(slowMo) && slowMo > 0 ? slowMo : undefined,
            // Occluded or unfocused headed windows are otherwise throttled, starving the Godot loop.
            args: ['--enable-features=SharedArrayBuffer', '--disable-backgrounding-occluded-windows', '--disable-renderer-backgrounding']
        });
        const context = await browser.newContext({ viewport });
        const page = await context.newPage();
        page.setDefaultTimeout(120000);
        page.setDefaultNavigationTimeout(120000);
        page.on('pageerror', (err: Error) => console.error('PAGE ERROR:', err));
        page.on('worker', (worker: Worker) => {
            worker.on('close', () => {});
        });

        const driver = new WorkshopDriver(browser, context, page, previewUrl);
        page.on('console', (msg: ConsoleMessage) => driver.observeConsole(msg.text()));

        await page.goto(previewUrl);
        await driver.waitForReady();
        return driver;
    }

    private observeConsole(text: string): void {
        if (!text.startsWith('CCGPU ') && !text.startsWith('CCGPU_TICK_TIMES') && !text.startsWith('CCGPU_RETAINED '))
            { this.recentConsole.push(text.slice(0, 300)); if (this.recentConsole.length > 40) this.recentConsole.shift(); }
        if (text.includes('CCGOAL_SOLVED')) this.capturedCount++;
        if (text.startsWith(ACK_PREFIX)) {
            try {
                this.acknowledgements.push({ ack: decodeAcknowledgement(text),
                    bytes: new Uint8Array(Buffer.from(text.slice(ACK_PREFIX.length), 'base64')) });
            } catch (error) {
                this.acknowledgements.push({ error: error instanceof Error ? error.message : String(error) });
            }
        }
        for (const waiter of this.consoleWaiters) waiter(); // A waiter may remove itself: a Set allows that.
    }

    // Resolves true as soon as the condition holds after a console line, false if it still fails when the timeout expires.
    private waitForConsole(condition: () => boolean, timeoutMs: number): Promise<boolean> {
        if (condition()) return Promise.resolve(true);
        return new Promise<boolean>(resolve => {
            const check = (): void => {
                if (!condition()) return;
                clearTimeout(timer);
                this.consoleWaiters.delete(check);
                resolve(true);
            };
            const timer = setTimeout(() => {
                this.consoleWaiters.delete(check);
                resolve(condition());
            }, timeoutMs);
            this.consoleWaiters.add(check);
        });
    }

    // Suites close in `finally`, so close() never throws (blind hunter 13): each finding is recorded and fails the test from a root
    // hook without replacing a failure the test already threw (tools/workshop-close-findings.ts).
    async close(): Promise<void> {
        for (const finding of await this.shutdown()) recordCloseFinding(finding);
    }

    /** For a suite's `after` hook only: nothing is in flight there to mask, so the findings fail this suite at once and
     *  node reports them against it (Murdoch-2 R2-F6), not against the file-level catch-all. */
    async closeAfterSuite(): Promise<void> {
        raiseCloseFindings(await this.shutdown(), 'after the suite');
    }

    private async shutdown(): Promise<Error[]> {
        try { await this.browser.close(); return []; }
        catch (error) { return [error instanceof Error ? error : new Error(`The browser did not close: ${String(error)}`)]; }
    }

    async reload(): Promise<void> {
        this.capturedCount = 0;
        this.solvedAtReset = undefined;
        this.currentLevel = WorkshopLevel.FreeWorkshop;
        this.fineRotateOpen = false;
        this.paletteScrolled = false;
        this.zRingHandleAngle = GIZMO_Z_HANDLE_START_RAD;
        this.acknowledgements = [];
        this.lastAcknowledged = undefined;
        this.phase = SimulationPhase.Building;
        await this.page.reload();
        await this.waitForReady();
    }

    async waitForReady(timeoutMs = 120000): Promise<void> {
        try {
            await this.page.waitForFunction(() => {
                const globals = globalThis;
                return globals.crossOriginIsolated === true &&
                    !document.getElementById('status') &&
                    globals.WorkshopPoseRing !== undefined &&
                    globals.WorkshopPoseRing.hasPoseRing(1) &&
                    globals.WorkshopAnimation !== undefined &&
                    globals.WorkshopAnimation.isAnimationQualified(1);
            }, undefined, { timeout: timeoutMs });
        } catch (error) {
            // Name the readiness condition that never held, and what the player sees, so a stuck start is diagnosable.
            const state = await this.page.evaluate(() => ({
                isolated: globalThis.crossOriginIsolated === true,
                status: document.getElementById('status')?.textContent?.slice(0, 300) ?? null,
                notice: document.getElementById('status-notice')?.textContent?.slice(0, 300) ?? null,
                poseRing: globalThis.WorkshopPoseRing?.hasPoseRing(1) ?? null,
                animationQualified: globalThis.WorkshopAnimation?.isAnimationQualified(1) ?? null,
            })).catch(stateError => ({ unavailable: String(stateError).slice(0, 200) }));
            throw new Error(`Workshop never became ready: ${JSON.stringify(state)}; recent console:\n${this.recentConsole.join('\n')}`,
                { cause: error });
        }
        // The overlay is removed once the client is qualified; Godot then enables the Build UI on its next process frame.
        await this.frames(READY_SETTLE_FRAMES);
    }

    // Wait until the page has rendered `count` more animation frames.
    private async frames(count: number): Promise<void> {
        const rendered = this.page.evaluate(async (n: number) => {
            // Anonymous callbacks remain self-contained when serialized by Playwright,
            // including when the TypeScript runner preserves function names.
            for (let frame = 0; frame < n; frame++) {
                await new Promise<number>(resolve => { requestAnimationFrame(resolve); });
            }
        }, count);
        await bounded(rendered, FRAME_TIMEOUT_MS, `${count} animation frames did not render within ${FRAME_TIMEOUT_MS} ms`);
    }

    // Press and release the left button at a point, holding it across several rendered frames so Godot UI controls register it.
    private async press(x: number, y: number): Promise<void> {
        await this.page.mouse.move(x, y);
        await this.page.mouse.down();
        await this.frames(4);
        await this.page.mouse.up();
    }

    // A click that only changes UI state (no Workshop command): wait until Godot has applied it.
    async clickAt(x: number, y: number): Promise<void> {
        await this.press(x, y);
        await this.frames(UI_SETTLE_FRAMES);
    }

    async pressKey(key: HeldKey): Promise<void> {
        await this.page.keyboard.press(key, { delay: KEY_HOLD_MS });
    }

    // Drag with the left button through a gizmo handle; the release is the commit.
    private async drag(fromX: number, fromY: number, toX: number, toY: number): Promise<void> {
        await this.page.mouse.move(fromX, fromY);
        await this.page.mouse.down();
        await this.frames(2);
        await this.page.mouse.move(toX, toY, { steps: 10 });
        await this.frames(2);
        await this.page.mouse.up();
    }

    // Perform an input that must issue exactly one Workshop command, then wait for its CCGPU acknowledgement: newer than the last
    // consumed one, Applied, in the phase the command's kind implies, and the only acknowledgement the input produced. A missing
    // acknowledgement means the UI ignored the input; a rejection reports its reason.
    // Returns the exact encoded acknowledgement it consumed: Story 9R.1 binds every snapshot to this entry.
    private async command(action: string, kind: UiCommand, operate: () => Promise<void>, settle = true): Promise<Uint8Array> {
        const mark = this.acknowledgements.length;
        await operate();
        const arrived = await this.waitForConsole(() => this.acknowledgements.length > mark, ACK_TIMEOUT_MS);
        if (!arrived) throw new Error(`${action}: no Workshop command acknowledgement (CCGPU) within ${ACK_TIMEOUT_MS} ms; the UI did not issue the command`);
        const entry = this.acknowledgements[mark];
        if ('error' in entry) throw new Error(`${action}: unreadable CCGPU acknowledgement (${entry.error})`);
        const ack = entry.ack;
        if (ack.outcome !== CommandOutcome.Applied) {
            throw new Error(`${action}: command ${nameOf(CommandOutcomeNames, ack.outcome)} (${nameOf(WorkshopRejectionNames, ack.reason)}) in phase ${nameOf(SimulationPhaseNames, ack.phase)}`);
        }
        const last = this.lastAcknowledged;
        if (last !== undefined && (ack.sequence <= last.sequence || ack.revision <= last.revision)) {
            throw new Error(`${action}: acknowledgement (sequence ${ack.sequence}, revision ${ack.revision}) is not newer than the last consumed one (sequence ${last.sequence}, revision ${last.revision})`);
        }
        const phase = PHASE_AFTER[kind];
        if (ack.phase !== phase) {
            throw new Error(`${action}: ${nameOf(CommandKindNames, kind)} acknowledged in phase ${nameOf(SimulationPhaseNames, ack.phase)}, expected ${nameOf(SimulationPhaseNames, phase)}`);
        }
        this.lastAcknowledged = ack;
        this.phase = ack.phase;
        // An acknowledged command may bring another lesson's parts list, which stands at its top: re-scroll before the next row.
        this.paletteScrolled = false;
        if (settle) await this.frames(UI_SETTLE_FRAMES);
        if (this.acknowledgements.length !== mark + 1) {
            throw new Error(`${action}: ${this.acknowledgements.length - mark} acknowledgements arrived; the input should issue exactly one ${nameOf(CommandKindNames, kind)}`);
        }
        return entry.bytes;
    }

    // A construction edit (placement, gizmo commit, wiring, level selection, Load) is installed once its Construct is acknowledged.
    private async construct(action: string, operate: () => Promise<void>): Promise<void> {
        await this.command(action, CommandKind.Construct, operate);
        this.paletteScrolled = false;
    }

    // High-level UI operations (encapsulating all UI button locations)
    async selectTool(kind: ToolKind): Promise<void> {
        await this.pressKey(HeldKey.Escape);
        await this.frames(UI_SETTLE_FRAMES);
        const level = this.currentLevel, free = level === WorkshopLevel.FreeWorkshop;
        const lessons = LESSONS_OFFERING[kind];
        if (!free && lessons?.includes(level) === false) throw new Error(`Level ${level} does not offer this ${lessons.length === 0 ? 'free-workshop part' : 'part'}`);
        const bottomRow = BOTTOM_ROW[kind];
        if (free && bottomRow !== undefined) {
            if (!this.paletteScrolled) await this.scrollPalette(2000);
            this.paletteScrolled = true;
            await this.clickAt(100, bottomRow);
            return;
        }
        if (free) {
            await this.scrollPalette(-2000);
            this.paletteScrolled = false;
        }
        const anchors: Partial<Record<ToolKind, { x: number; y: number }>> = UI_ANCHORS.palette;
        const anchor = LEVEL_ROWS[level]?.[kind] ?? anchors[kind];
        if (!anchor) throw new Error(`Unknown tool: ${kind}`);
        await this.clickAt(anchor.x, anchor.y);
    }

    private async scrollPalette(distance: number): Promise<void> {
        await this.page.mouse.move(100, 500);
        for (let i = 0; i < 4; i++) {
            await this.page.mouse.wheel(0, distance);
            await this.frames(2);
        }
    }

    async selectLevel(level: WorkshopLevel): Promise<void> {
        // Re-choosing the shown level is not a level change, and the picker only submits a construction in Build mode.
        if (level === this.currentLevel) throw new Error(`selectLevel(${level}): already the current level (a reload lands on free_workshop)`);
        if (this.phase !== SimulationPhase.Building) throw new Error(`selectLevel(${level}): the picker only changes level in Build mode, not ${nameOf(SimulationPhaseNames, this.phase)}`);
        await this.press(UI_ANCHORS.picker.button.x, UI_ANCHORS.picker.button.y);
        await this.frames(1); // the picker popup opens on this frame
        const opened = Date.now();
        await this.frames(UI_SETTLE_FRAMES);
        await this.holdUntil(opened + PICKER_OPEN_GUARD_MS);
        // Choosing a level submits the level's construction to the page's existing worker (the worker client is created once per page
        // and is never recreated), so the page readiness predicate is already true here: wait for that Construct's acknowledgement.
        await this.construct(`selectLevel(${level})`, () => this.press(UI_ANCHORS.picker[level].x, UI_ANCHORS.picker[level].y));
        this.currentLevel = level;
        this.fineRotateOpen = false;
    }

    // Toggle the authored puzzle's hint through its real button (reveal on the first press, hide on the next).
    async showHint(): Promise<void> {
        const anchors: Partial<Record<WorkshopLevel, { readonly x: number; readonly y: number }>> = UI_ANCHORS.hint;
        const anchor = anchors[this.currentLevel];
        if (!anchor) throw new Error(`Level ${this.currentLevel} has no hint button`);
        await this.clickAt(anchor.x, anchor.y);
    }

    async selectPartAt(x: number, y: number): Promise<void> {
        await this.pressKey(HeldKey.Escape);
        await this.frames(UI_SETTLE_FRAMES);
        await this.clickAt(x, y);
    }

    // Press the control at (x, y) that commits an edit, and return only once its Construct is acknowledged: the edit is
    // installed, not merely clicked. Wall-clock sleeps race the Godot frame when the page's main thread is slow
    // (Story 9.4b, cat-005 "3600 !== 120").
    async commitAt(x: number, y: number): Promise<void> {
        await this.construct(`commitAt(${x}, ${y})`, () => this.press(x, y));
    }

    // Wait until Godot has rendered and applied the inputs so far (a UI-only step has no acknowledgement to wait for).
    async settle(): Promise<void> {
        await this.frames(UI_SETTLE_FRAMES);
    }

    // signalRows: connection rows the selected part shows above its dock (a Domino shows "Connect ActivationOut"; a wired part adds "Disconnect signal").
    async setPartMode(mode: PartMode,signalRows = 0): Promise<void> {
        const anchor = UI_ANCHORS.dock[this.currentLevel][mode];
        if (!anchor) throw new Error(`Unknown part mode ${mode} for level ${this.currentLevel}`);
        const y = this.currentLevel === WorkshopLevel.FreeWorkshop ? anchor.y : anchor.y + signalRows * UI_ANCHORS.signalRowHeight;
        await (mode === PartMode.Delete ? this.construct('setPartMode(delete)', () => this.press(anchor.x, y)) : this.clickAt(anchor.x, y));
    }

    // Rotate the selected part about Z in 5° steps through the Workshop menu's Fine rotate row (positive steps press "Tilt +").
    // Closing the menu with Escape also deselects the part, so select it again afterwards. Idempotent: the toggle is pressed only while closed.
    async tiltSelectedByFineRotate(steps: number): Promise<void> {
        await this.openMenu();
        if (!this.fineRotateOpen) {
            await this.clickAt(UI_ANCHORS.fineRotate.toggle.x, UI_ANCHORS.fineRotate.toggle.y);
            this.fineRotateOpen = true;
        }
        await this.page.mouse.move(UI_ANCHORS.fineRotate.scrollAt.x, UI_ANCHORS.fineRotate.scrollAt.y);
        await this.page.mouse.wheel(0, 2000);
        await this.frames(SCROLL_SETTLE_FRAMES);
        const button = steps >= 0 ? UI_ANCHORS.fineRotate.tilt.increase : UI_ANCHORS.fineRotate.tilt.decrease;
        for (let i = 0; i < Math.abs(steps); i++) await this.construct('tiltSelectedByFineRotate', () => this.press(button.x, button.y));
        await this.page.mouse.wheel(0, -2000);
        await this.frames(SCROLL_SETTLE_FRAMES);
        await this.closeMenu();
    }

    // Drag the Z ring's handle (front view: a screen circle around the part) by `degrees`.
    async tiltSelectedRamp(centerX: number, centerY: number, degrees = -20): Promise<void> {
        const radius = 106;
        const startRad = this.zRingHandleAngle;
        const targetRad = startRad + (degrees * Math.PI / 180);

        const startX = Math.round(centerX + radius * Math.cos(startRad));
        const startY = Math.round(centerY - radius * Math.sin(startRad));
        const targetX = Math.round(centerX + radius * Math.cos(targetRad));
        const targetY = Math.round(centerY - radius * Math.sin(targetRad));

        try {
            await this.construct('tiltSelectedRamp', () => this.drag(startX, startY, targetX, targetY));
        } finally {
            this.zRingHandleAngle = targetRad; // a rotate drag leaves the handle at its release angle even when the commit fails
        }
    }

    // Rotate the selected free-workshop Wall at the placement origin (0, 3, 0) about Z by `degrees` with its Z ring handle (3D view:
    // the ring projects to an ellipse). A placed part inherits the gizmo mode of the previous selection (Move after a lift), so the
    // dock's Rotate mode is chosen first.
    async tiltSelectedWall(degrees: number): Promise<void> {
        if (this.currentLevel !== WorkshopLevel.FreeWorkshop) throw new Error(`tiltSelectedWall projects through the free-workshop camera, not ${this.currentLevel}`);
        await this.setPartMode(PartMode.Rotate);
        const ringPoint = (angle: number): { x: number; y: number } => {
            const x = WALL_GIZMO_RADIUS_M * Math.cos(angle), y = WALL_GIZMO_RADIUS_M * Math.sin(angle);
            return {
                x: Math.round(FREE_VIEW_ORIGIN.x + FREE_VIEW_PX_PER_M.xx * x),
                y: Math.round(FREE_VIEW_ORIGIN.y + FREE_VIEW_PX_PER_M.xy * x - FREE_VIEW_PX_PER_M.up * y),
            };
        };
        const targetRad = this.zRingHandleAngle + degrees * Math.PI / 180;
        const from = ringPoint(this.zRingHandleAngle), to = ringPoint(targetRad);
        try {
            await this.construct('tiltSelectedWall', () => this.drag(from.x, from.y, to.x, to.y));
        } finally {
            this.zRingHandleAngle = targetRad; // a rotate drag leaves the handle at its release angle even when the commit fails
        }
    }

    async liftSelectedPart(deltaY = 100, centerX = 720, centerY = 485, handleOffsetY = 58): Promise<void> {
        const handleX = centerX;
        const handleY = centerY - handleOffsetY;
        await this.construct('liftSelectedPart', () => this.drag(handleX, handleY, handleX, handleY - deltaY));
    }

    async resizeSelectedWall(deltaX = 70, centerX = 720, centerY = 485): Promise<void> {
        const fromX = centerX + 102;
        const fromY = centerY + 33;
        const deltaY = Math.round(deltaX * 0.3);
        await this.construct('resizeSelectedWall', () => this.drag(fromX, fromY, fromX + deltaX, fromY + deltaY));
    }

    /** Story 9R.7: stretch the selected part along one local axis by `deltaMetres` with that axis's real square handle. The dock's
     *  Resize mode is chosen first; `handle` is the square's screen point and `metre` the projected screen vector of one metre along
     *  the axis. Both faces move about the fixed centre, so the pointer travels half the change. Shift is held, so the committed size
     *  snaps to 0.1 m. The release is one acknowledged edit. */
    async resizeSelectedPart(handle: { x: number; y: number }, metre: { x: number; y: number }, deltaMetres: number): Promise<void> {
        await this.setPartMode(PartMode.Resize);
        const to = { x: Math.round(handle.x + metre.x * deltaMetres / 2), y: Math.round(handle.y + metre.y * deltaMetres / 2) };
        await this.page.keyboard.down('Shift');
        try { await this.construct('resizeSelectedPart', () => this.drag(handle.x, handle.y, to.x, to.y)); }
        finally { await this.page.keyboard.up('Shift'); }
    }

    /** Story 9R.7: the same resize drag, cancelled with Escape before the release: no command is issued. */
    async resizeSelectedPartCancelled(handle: { x: number; y: number }, metre: { x: number; y: number }, deltaMetres: number): Promise<void> {
        await this.setPartMode(PartMode.Resize);
        const to = { x: Math.round(handle.x + metre.x * deltaMetres / 2), y: Math.round(handle.y + metre.y * deltaMetres / 2) };
        await this.expectNoCommand('resizeSelectedPartCancelled', async () => {
            await this.page.mouse.move(handle.x, handle.y);
            await this.page.mouse.down();
            await this.frames(2);
            await this.page.mouse.move(to.x, to.y, { steps: 10 });
            await this.frames(2);
            await this.pressKey(HeldKey.Escape);
            await this.frames(2);
            await this.page.mouse.up();
        });
    }

    /** Story 9R.7: choose an authored lesson's precision with the Workshop menu's slider (Forgiving 0, Balanced 0.45, Precise 1); the
     *  new receiver assistance is one acknowledged edit. */
    async setPrecision(level: Precision): Promise<void> {
        if (this.currentLevel === WorkshopLevel.FreeWorkshop) throw new Error('setPrecision: the free workshop has no authored precision');
        const x = { [Precision.Forgiving]: 1040, [Precision.Balanced]: 1200, [Precision.Precise]: 1396 }[level];
        await this.openMenu();
        await this.construct(`setPrecision(${level})`, () => this.press(x, 350));
        await this.closeMenu();
    }

    readCaptured(): Promise<number> {
        return Promise.resolve(this.capturedCount);
    }

    // Resolves as soon as CCGOAL_SOLVED prints after this call (then lets the UI and animation outputs of that solve land for a few
    // frames), or when the timeout expires; returns how many solves printed during the wait.
    async waitForGoalSolved(timeoutMs: number): Promise<number> {
        const mark = this.capturedCount;
        if (await this.waitForConsole(() => this.capturedCount > mark, timeoutMs)) await this.frames(UI_SETTLE_FRAMES);
        return this.capturedCount - mark;
    }

    async openMenu(): Promise<void> {
        await this.clickAt(UI_ANCHORS.menu.button.x, UI_ANCHORS.menu.button.y);
        await this.frames(UI_SETTLE_FRAMES);
    }

    async closeMenu(): Promise<void> {
        await this.pressKey(HeldKey.Escape);
        await this.frames(UI_SETTLE_FRAMES);
    }

    // Returns the Save acknowledgement the command consumed (its committed read is the Build-phase state) and the newest save, which has that machine.
    async save(): Promise<{ acknowledgement: Uint8Array; slot: Uint8Array }> {
        await this.openMenu();
        const acknowledgement = await this.command('save', CommandKind.Save, () => this.press(UI_ANCHORS.menu.save.x, UI_ANCHORS.menu.save.y));
        // The page does not wait for the browser to store the machine, and one that is saved already gets no new entry to wait for.
        await this.frames(READY_SETTLE_FRAMES);
        const slot = await this.readNewestSave();
        await this.closeMenu();
        return { acknowledgement, slot };
    }

    /** Story 9R.1: the exact Run/Reset snapshot, through actual UI (the Workshop menu's Save) in Build mode: the committed read of
     *  the Save acknowledgement and the authored construction it stored (tools/e2e/run-reset-snapshot.ts). */
    async captureSnapshot(bench: SnapshotBench): Promise<RunResetSnapshot> {
        if (this.phase !== SimulationPhase.Building) {
            throw new Error(`captureSnapshot: Save is a Build-mode command, not ${nameOf(SimulationPhaseNames, this.phase)}`);
        }
        const { acknowledgement, slot } = await this.save();
        return snapshotFrom(acknowledgement, slot, bench);
    }

    /** Story 9R.1, no vacuous cycle: pauses the running machine through the Workshop menu and asserts that the Pause
     *  acknowledgement's committed read is past tick 0 and differs from S0. The next reset() resets from Paused. Returns that
     *  mid-run committed read (for a suite's boundary assertions). */
    async expectRunAdvanced(s0: RunResetSnapshot): Promise<RunResetSnapshot> {
        await this.openMenu();
        const acknowledgement = await this.command('expectRunAdvanced (pause)', CommandKind.Pause,
            () => this.press(UI_ANCHORS.menu.pause.x, UI_ANCHORS.menu.pause.y));
        await this.closeMenu();
        const paused = readSnapshot(acknowledgement);
        assertRunAdvanced(s0, paused);
        return paused;
    }

    /** Story 9R.1: after a Reset, the decoded snapshot equals S0 (first differing path named) and no goal solved since.
     *  Returns the post-Reset snapshot for a suite's element-specific assertions. */
    async expectResetMatches(s0: RunResetSnapshot): Promise<RunResetSnapshot> {
        if (this.solvedAtReset === undefined) throw new Error('expectResetMatches: no Reset was acknowledged on this page');
        const solvedAtReset = this.solvedAtReset;
        const s1 = await this.captureSnapshot({ bodies: s0.bodies });
        assertSnapshotEqual(s0, s1);
        if (this.capturedCount !== solvedAtReset) {
            throw new Error(`expectResetMatches: ${this.capturedCount - solvedAtReset} CCGOAL_SOLVED after the Reset`);
        }
        return s1;
    }

    /** Reads the player's newest save without issuing a Workshop command or creating or upgrading its database. */
    async readNewestSave(): Promise<Uint8Array> {
        const savedBytes = await this.page.evaluate(({ database, store, place }: { database: string; store: string; place: string }) =>
            new Promise<number[] | null>((resolve, reject) => {
                const request = indexedDB.open(database);
                request.onupgradeneeded = () => request.transaction?.abort();
                request.onerror = () => reject(new Error(`Construction database ${database} is unavailable: ${request.error?.message ?? 'no detail'}`));
                request.onsuccess = () => {
                    const connection = request.result;
                    try {
                        const transaction = connection.transaction(store, 'readonly');
                        const read = transaction.objectStore(store).index('place').getAll(place);
                        transaction.oncomplete = () => {
                            connection.close();
                            const bytes = read.result.at(-1)?.bytes;
                            if (!(bytes instanceof Uint8Array)) { resolve(null); return; }
                            resolve([...bytes]);
                        };
                        transaction.onabort = () => {
                            connection.close();
                            reject(new Error(`Construction slot read aborted: ${transaction.error?.message ?? 'no detail'}`));
                        };
                    } catch (error) {
                        connection.close();
                        reject(error);
                    }
                };
            }), { database: CONSTRUCTION_DATABASE, store: CONSTRUCTION_STORE, place: OWN_SAVES });
        if (!savedBytes) {
            throw new Error('The player has no save, or it does not contain a byte array');
        }
        const bytes = new Uint8Array(savedBytes);
        try { decodeSavedConstruction(bytes); }
        catch (error) { throw new Error('The newest save does not contain a current SavedConstruction', { cause: error }); }
        return bytes;
    }

    /** Loads the newest save: the list, which closes the menu, opens with its first row chosen. */
    async load(): Promise<void> {
        await this.openMenu();
        await this.press(UI_ANCHORS.menu.load.x, UI_ANCHORS.menu.load.y);
        await this.frames(READY_SETTLE_FRAMES);
        await this.construct('load', () => this.page.keyboard.press('Enter'));
    }

    /** Story 9A.2: stores these bytes (a damaged or foreign save) as the newest save through IndexedDB, as storage
     *  corruption or a save from another build would leave it. Never creates or upgrades the database. */
    async writeSavedSlot(bytes: Uint8Array): Promise<void> {
        await this.page.evaluate(({ database, store, place, data }: { database: string; store: string; place: string; data: number[] }) =>
            new Promise<void>((resolve, reject) => {
                const request = indexedDB.open(database);
                request.onupgradeneeded = () => request.transaction?.abort();
                request.onerror = () => reject(new Error(`Construction database ${database} is unavailable: ${request.error?.message ?? 'no detail'}`));
                request.onsuccess = () => {
                    const connection = request.result;
                    const transaction = connection.transaction(store, 'readwrite');
                    transaction.objectStore(store).add({ place, time: Date.now(), bytes: new Uint8Array(data) });
                    transaction.oncomplete = () => { connection.close(); resolve(); };
                    transaction.onabort = () => { connection.close(); reject(new Error(`Construction slot write aborted: ${transaction.error?.message ?? 'no detail'}`)); };
                };
            }), { database: CONSTRUCTION_DATABASE, store: CONSTRUCTION_STORE, place: OWN_SAVES, data: [...bytes] });
    }

    /** Story 9A.2: opens the list of saves when the newest save fails structural pre-validation. The Workshop issues no
     *  command (no CCGPU acknowledgement arrives) and reports the typed refusal on its UI rejection channel; returns that line. */
    async loadRefused(): Promise<string> {
        const rejections: string[] = [], acknowledgements: string[] = [];
        const listener = (message: ConsoleMessage): void => {
            const text = message.text();
            if (text.startsWith('CCGPU_UI_REJECTION ')) rejections.push(text);
            if (text.startsWith(ACK_PREFIX)) acknowledgements.push(text);
        };
        this.page.on('console', listener);
        try {
            await this.openMenu();
            await this.press(UI_ANCHORS.menu.load.x, UI_ANCHORS.menu.load.y);
            const started = Date.now();
            while (rejections.length === 0 && Date.now() - started < ACK_TIMEOUT_MS) await this.frames(UI_SETTLE_FRAMES);
            await this.frames(READY_SETTLE_FRAMES);
            await this.page.keyboard.press('Escape');
        } finally { this.page.off('console', listener); }
        if (rejections.length !== 1) throw new Error(`loadRefused: expected one UI rejection, got ${rejections.length}`);
        if (acknowledgements.length > 0) throw new Error(`loadRefused: the refused Load issued ${acknowledgements.length} command(s)`);
        return rejections[0]!;
    }

    async pauseSimulation(): Promise<void> {
        await this.openMenu();
        await this.command('pauseSimulation', CommandKind.Pause, () => this.press(UI_ANCHORS.menu.pause.x, UI_ANCHORS.menu.pause.y));
        await this.closeMenu();
    }

    /** One Step from Paused through the Workshop menu. Returns that Step acknowledgement's committed read (Story 9R.5: the exact
     *  per-tick activations and memory rows a suite reads tick by tick). */
    async stepSimulation(): Promise<RunResetSnapshot> {
        await this.openMenu();
        const acknowledgement = await this.command('stepSimulation', CommandKind.Step, () => this.press(1212,246));
        await this.closeMenu();
        return readSnapshot(acknowledgement);
    }

    async resumeSimulation(): Promise<void> {
        await this.openMenu();
        await this.command('resumeSimulation', CommandKind.Resume, () => this.press(UI_ANCHORS.menu.resume.x, UI_ANCHORS.menu.resume.y));
        await this.closeMenu();
    }

    // Space from Build mode: wait for the Run acknowledgement and the first pose-ring publication of the new run (the ring is written
    // only while running, so until then it still holds the previous run). windowMs is a deliberate real-time physics window: the call
    // returns no earlier than windowMs after the key press.
    async run(windowMs = 0): Promise<void> {
        const before = await this.readLatestPose();
        if (!before) throw new Error('run: the pose ring is unreadable in Build mode');
        const pressed = Date.now();
        await this.command('run (Space)', CommandKind.Run, () => this.pressKey(HeldKey.Space), false);
        await this.waitForPublicationAfter(before);
        await this.holdUntil(pressed + windowMs);
    }

    // Space while running: wait until the Reset is acknowledged and the Build UI is back. holdMs is a deliberate real-time window
    // measured from the key press (for example a drain for cosmetic pulses already in flight from the retired world).
    async reset(holdMs = 0): Promise<void> {
        await this.frames(UI_SETTLE_FRAMES); // the preceding Run's UI continuation has released the command gate
        const pressed = Date.now();
        await this.command('reset (Space)', CommandKind.Reset, () => this.pressKey(HeldKey.Space));
        this.solvedAtReset = this.capturedCount;
        await this.holdUntil(pressed + holdMs);
    }

    private async holdUntil(deadline: number): Promise<void> {
        const remaining = deadline - Date.now();
        if (remaining > 0) await this.page.waitForTimeout(remaining);
    }

    // The new run owns the latest slot once that slot was rewritten after the key press: its sequence exceeds every slot sequence read
    // before the press (the writer has one monotonic publication sequence across all slots) and its capture time is later than
    // the pre-Run slot's. Build mode publishes nothing.
    private async waitForPublicationAfter(before: WorkshopPoseSlot): Promise<void> {
        try {
            await this.page.waitForFunction(({ sequence, timestamp }: { sequence: string; timestamp: string }) => {
                const slot = globalThis.WorkshopPoseRing?.readLatestPoseSlot(1);
                return slot !== null && slot !== undefined && slot.sequence > BigInt(sequence) && slot.timestamp > BigInt(timestamp);
            }, { sequence: before.sequence, timestamp: before.timestamp }, { timeout: PUBLICATION_TIMEOUT_MS, polling: 5 });
        } catch (error) {
            throw new Error(`run: no pose-ring publication newer than sequence ${before.sequence} / capture ${before.timestamp} within ${PUBLICATION_TIMEOUT_MS} ms of the Run acknowledgement`, { cause: error });
        }
    }

    // Wire an activation signal source → target purely through the Godot connection buttons.
    async connectActivation(source: { x: number; y: number; panel: ConnectPanel }, target: { x: number; y: number }): Promise<void> {
        await this.selectPartAt(source.x, source.y);
        const connect = UI_ANCHORS.connections.connect[source.panel];
        await this.clickAt(connect.x, connect.y);
        await this.clickAt(target.x, target.y);
        const choice = this.currentLevel === WorkshopLevel.FreeWorkshop ? UI_ANCHORS.connections.choice.free_workshop : UI_ANCHORS.connections.choice.authored;
        await this.construct('connectActivation', () => this.press(choice.x, choice.y));
    }

    // Lift a freshly placed part and drop a different part kind directly beneath it (free workshop placement plane is y = 3 m).
    async stackUnderLiftedBall(kind: ToolKind.Wall | ToolKind.Bumper | ToolKind.Receiver,liftPixels = 150, x = 720, y = 485): Promise<void> {
        await this.selectPartAt(x, y);
        await this.setPartMode(PartMode.Move);
        await this.liftSelectedPart(liftPixels, x, y);
        await this.selectTool(kind);
        await this.placeOnCanvas(x, y);
    }

    // Placing puzzle elements on the canvas (x/y coordinates are reserved exclusively for 3D canvas coordinates); the placed part is
    // then selected.
    async placeOnCanvas(x: number, y: number): Promise<void> {
        await this.construct(`placeOnCanvas(${x}, ${y})`, () => this.press(x, y));
    }

    /** Story 9R.6: perform a UI input that must issue no Workshop command (a hover preview, a refused edit): after it, `frames`
     *  rendered frames pass with no new CCGPU acknowledgement. */
    async expectNoCommand(action: string, operate: () => Promise<void>, frames = 20): Promise<void> {
        const mark = this.acknowledgements.length;
        await operate();
        await this.frames(frames);
        if (this.acknowledgements.length !== mark) {
            throw new Error(`${action}: ${this.acknowledgements.length - mark} Workshop command(s) were issued; the input must issue none`);
        }
    }

    /** Move the pointer over the bench (the placement preview follows it) and let Godot render it. Issues no command. */
    async hoverCanvas(x: number, y: number): Promise<void> {
        await this.expectNoCommand(`hoverCanvas(${x}, ${y})`, () => this.page.mouse.move(x, y, { steps: 4 }));
    }

    // Open the Workshop menu's Fine rotate rows (scrolled to their fixed positions), press `buttons`, then scroll back.
    private async pressFineRotate(buttons: readonly { x: number; y: number }[], press: (at: { x: number; y: number }) => Promise<void>): Promise<void> {
        await this.openMenu();
        if (!this.fineRotateOpen) {
            await this.clickAt(UI_ANCHORS.fineRotate.toggle.x, UI_ANCHORS.fineRotate.toggle.y);
            this.fineRotateOpen = true;
        }
        await this.page.mouse.move(UI_ANCHORS.fineRotate.scrollAt.x, UI_ANCHORS.fineRotate.scrollAt.y);
        await this.page.mouse.wheel(0, 2000);
        await this.frames(SCROLL_SETTLE_FRAMES);
        for (const at of buttons) await press(at);
        await this.page.mouse.wheel(0, -2000);
        await this.frames(SCROLL_SETTLE_FRAMES);
    }

    /** Story 9R.6: turn and lift the placement preview of the chosen part through the Fine rotate rows (tilt ±5° about Z, turn ±5°
     *  about Y, height ±0.5 m per step). The preview is presentation only, so no press issues a command. The menu closes through its
     *  own button, because Escape would cancel the chosen part. */
    async adjustPreview(steps: { tilt?: number; turn?: number; height?: number }): Promise<void> {
        const presses: { x: number; y: number }[] = [];
        const add = (count: number | undefined, more: { x: number; y: number }, less: { x: number; y: number }): void => {
            for (let i = 0; i < Math.abs(count ?? 0); i++) presses.push((count ?? 0) > 0 ? more : less);
        };
        add(steps.tilt, UI_ANCHORS.fineRotate.tilt.increase, UI_ANCHORS.fineRotate.tilt.decrease);
        add(steps.turn, UI_ANCHORS.fineRotate.turn.increase, UI_ANCHORS.fineRotate.turn.decrease);
        add(steps.height, UI_ANCHORS.fineRotate.height.up, UI_ANCHORS.fineRotate.height.down);
        await this.expectNoCommand('adjustPreview', async () => {
            await this.pressFineRotate(presses, at => this.clickAt(at.x, at.y));
            await this.clickAt(UI_ANCHORS.menu.button.x, UI_ANCHORS.menu.button.y);
        });
    }

    /** Story 9R.6: raise (positive) or lower the selected part by 0.5 m per step through the Fine rotate "Height" row; each step is
     *  one acknowledged edit. Closing the menu with Escape also deselects the part. */
    async liftSelectedByHeight(steps: number): Promise<void> {
        const button = steps >= 0 ? UI_ANCHORS.fineRotate.height.up : UI_ANCHORS.fineRotate.height.down;
        await this.pressFineRotate(Array.from({ length: Math.abs(steps) }, () => button),
            at => this.construct('liftSelectedByHeight', () => this.press(at.x, at.y)));
        await this.closeMenu();
    }

    /** Story 9R.6: drag a placed part across the bench from its screen point and release; the release commits one edit. */
    async dragPart(fromX: number, fromY: number, toX: number, toY: number): Promise<void> {
        await this.selectPartAt(fromX, fromY);
        await this.construct(`dragPart(${fromX}, ${fromY} -> ${toX}, ${toY})`, () => this.drag(fromX, fromY, toX, toY));
    }

    /** Story 9R.6: the same drag on a part that must not move (a locked fixture): no command is issued. */
    async dragPartRefused(fromX: number, fromY: number, toX: number, toY: number): Promise<void> {
        await this.selectPartAt(fromX, fromY);
        await this.expectNoCommand(`dragPartRefused(${fromX}, ${fromY})`, () => this.drag(fromX, fromY, toX, toY));
    }

    /** Press "↺ Undo": one acknowledged construction edit. */
    async undo(): Promise<void> {
        await this.construct('undo', () => this.press(UI_ANCHORS.undo.x, UI_ANCHORS.undo.y));
    }

    // Read the lock-free zero-copy pose ring from SharedArrayBuffer
    async readLatestPose(retries = 5, retryDelayMs = 10): Promise<WorkshopPoseSlot | null> {
        for (let attempt = 0; attempt <= retries; attempt++) {
            const result = await this.page.evaluate((): WorkshopPoseSlot | null => {
                const slot = globalThis.WorkshopPoseRing?.readLatestPoseSlot(1);
                if (!slot) return null;
                return {
                    sequence: slot.sequence.toString(),
                    timestamp: slot.timestamp.toString(),
                    bodyCount: slot.bodies.length,
                    bodies: slot.bodies.map((b: WorkshopBodyPose) => ({
                        id: b.id,
                        px: b.px,
                        py: b.py,
                        pz: b.pz,
                        qx: b.qx,
                        qy: b.qy,
                        qz: b.qz,
                        qw: b.qw,
                        vx: b.vx,
                        vy: b.vy,
                        vz: b.vz,
                        flags: b.flags,
                    }))
                };
            });
            if (result !== null) return result;
            if (attempt < retries) {
                // Lock-free reader backoff: a slot being rewritten is retried after the writer finishes.
                await this.page.waitForTimeout(retryDelayMs);
            }
        }
        return null;
    }

    // Animation telemetry methods driven by the dedicated 60 Hz WebAssembly animation worker
    async isAnimationQualified(): Promise<boolean> {
        return await this.page.evaluate(() => globalThis.WorkshopAnimation?.isAnimationQualified(1) === true);
    }

    async readAnimationSampleCount(): Promise<number> {
        return await this.page.evaluate(() => globalThis.WorkshopAnimation?.readAnimationSampleCount(1) ?? 0);
    }

    async readLastAnimationSample(targetId: number | string = 2): Promise<AnimationSampleRecord | null> {
        return await this.page.evaluate((tid: string) => globalThis.WorkshopAnimation?.readLastAnimationSample(1, tid) ?? null, targetId.toString());
    }

    async readAllAnimationSamples(): Promise<AnimationSampleRecord[]> {
        return await this.page.evaluate(() => globalThis.WorkshopAnimation?.readAllAnimationSamples(1) ?? []);
    }

    async readAnimationSamplesForTarget(targetId: number | string = 2): Promise<AnimationSampleRecord[]> {
        return await this.page.evaluate((tid: string) => globalThis.WorkshopAnimation?.readAnimationSamplesForTarget(1, tid) ?? [], targetId.toString());
    }
}
