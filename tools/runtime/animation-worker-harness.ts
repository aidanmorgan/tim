// The shipped Animation worker.js evaluated with a managed export boundary (never a game solver), shared by the Animation transport
// harnesses. The stand-in host records what the worker hands it and asks for ticks in order, as the managed worker does.
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import vm from 'node:vm';
import type { MessagePort } from 'node:worker_threads';
import * as eventRingCursor from '../../CuriousContraptions.web/wwwroot/event-ring-cursor.js';
import * as tickRing from '../../CuriousContraptions.web/wwwroot/tick-ring.js';
import type { AnimationImports } from './worker-contracts.js';

interface Posted { failure?: boolean; animationOutput?: Uint8Array; animationBatch?: Uint8Array; }
interface WorkerEvent { data: unknown; ports: readonly Pick<MessagePort, 'close'>[]; }
interface WorkerSelf { postMessage: (value: Posted, transfer?: ArrayBuffer[]) => void; close: () => void; onmessage: (event: WorkerEvent) => void; }
const source = await readFile('CuriousContraptions.Animation.Worker/wwwroot/worker.js', 'utf8');
const NoTick = -1;
class ControlledPort {
    onmessage: ((event: WorkerEvent) => void) | null = null;
    closed = 0;
    start(): void {} close(): void { this.closed++; this.onmessage = null; }
}

/** The worker under test: what it was given, what it did with it, and the ways to speak to it. */
export interface AnimationWorkerHarness {
    imports: AnimationImports;
    controls: Uint8Array[]; reads: Uint8Array[]; messages: Posted[]; deliveries: Uint8Array[];
    installed: { epoch: number }; wanted: { tick: number }; served: { turns: number; deliveriesBefore: number[]; readsBeforeControl: number[] };
    turn: () => void;
    receive: (data: unknown, ports?: readonly MessagePort[]) => void;
    send: (data: unknown, ports?: readonly MessagePort[]) => void;
    failures: () => number;
    close: () => void;
    readonly attachments: number; readonly closed: number; readonly ownedClosed: number; readonly browserControls: number;
}

export async function animationWorker(): Promise<AnimationWorkerHarness> {
    let imports!: AnimationImports, service!: () => void;
    let attachments = 0, closed = 0, browserControls = 0;
    class ObservedCursor extends eventRingCursor.EventRingCursor {
        override attach(buffer: SharedArrayBuffer): void { super.attach(buffer); attachments++; }
    }
    const controls: Uint8Array[] = [], reads: Uint8Array[] = [], messages: Posted[] = [], deliveries: Uint8Array[] = [], channel = { port1: new ControlledPort() };
    // Story 9A.23: the installed epoch the reader may consume. EventRecords refuses a delivery of another epoch exactly as
    // WorkshopDeclaredPresentation.AcceptEvents does ("Foreign event ring epoch."), so a leak faults the worker.
    const installed = { epoch: 0 };
    /** The next tick that the host wants, or `NoTick` while it waits for an installation; how many turns it has served; and what it had heard
     *  before each turn and each message of the schedule. */
    const wanted = { tick: 1 }, served = { turns: 0, deliveriesBefore: [] as number[], readsBeforeControl: [] as number[] };
    const host = {
        Bootstrap: () => {}, AnimationControl: () => { browserControls++; },
        Service: () => { served.turns++; served.deliveriesBefore.push(deliveries.length); },
        ScheduleControl: (bytes: Uint8Array) => { controls.push(bytes); served.readsBeforeControl.push(reads.length); },
        WantedTick: (newest: number) => wanted.tick !== NoTick && wanted.tick <= newest ? wanted.tick : NoTick,
        CommittedRead: (bytes: Uint8Array) => { reads.push(bytes); wanted.tick++; },
        EventEpoch: () => installed.epoch.toString(), EventRecords: (bytes: Uint8Array) => {
            if (new DataView(bytes.buffer, bytes.byteOffset, 8).getBigUint64(0, true) !== BigInt(installed.epoch)) {
                throw new Error('Foreign event ring epoch.');
            }
            deliveries.push(bytes);
        }
    };
    const runtime = {
        setModuleImports: (_: string, value: AnimationImports) => { imports = value; },
        getAssemblyExports: () => Promise.resolve({ CuriousContraptions: { Animation: { Worker: { Program: host } } } }),
        getConfig: () => ({ mainAssemblyName: 'AnimationControl' })
    };
    const self: WorkerSelf = { onmessage: () => {}, postMessage: (value, transfer = []) => { messages.push(structuredClone(value, { transfer })); }, close: () => { closed++; } };
    const context = vm.createContext({ self, Uint8Array, DataView, ArrayBuffer, MessagePort: ControlledPort, SharedArrayBuffer,
        Number, Error, Map, BigInt, console, setInterval: (callback: () => void) => { service = callback; return 1; }, clearInterval: () => {} });
    const module = new vm.SourceTextModule(source, { context });
    const synthetic = (values: Record<string, unknown>): vm.SyntheticModule => new vm.SyntheticModule(Object.keys(values),
        function setExports() { for (const [name, value] of Object.entries(values)) this.setExport(name, value); }, { context });
    await module.link(name => {
        if (name === './_framework/dotnet.js') return synthetic({ dotnet: { withModuleConfig() { return this; }, create: () => Promise.resolve(runtime) } });
        if (name === '../event-ring-cursor.js') return synthetic({ ...eventRingCursor, EventRingCursor: ObservedCursor });
        if (name === '../tick-ring.js') return synthetic({ ...tickRing });
        throw new Error(`Unexpected import ${name}`);
    });
    await module.evaluate();
    self.onmessage({ data: { bootstrap: new Uint8Array(16), masterPort: channel.port1 }, ports: [channel.port1] });
    const masterMessage = channel.port1.onmessage;
    assert.ok(masterMessage);
    return {
        imports, controls, reads, messages, deliveries, installed, wanted, served, turn: () => service(),
        receive: (data: unknown, ports: readonly MessagePort[] = []) => self.onmessage({ data, ports }),
        failures: () => messages.filter(message => message.failure).length,
        get attachments(): number { return attachments; }, get closed(): number { return closed; }, get ownedClosed(): number { return channel.port1.closed; },
        get browserControls(): number { return browserControls; },
        send: (data: unknown, ports: readonly MessagePort[] = []) => masterMessage({ data, ports }),
        close: () => channel.port1.close()
    };
}
