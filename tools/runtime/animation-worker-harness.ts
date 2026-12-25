// The shipped Animation worker.js evaluated with a managed export boundary (never a game solver), shared by the Animation transport
// harnesses. The stand-in host records what the worker hands it; its read admission is the test's to set.
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import vm from 'node:vm';
import type { MessagePort } from 'node:worker_threads';
import * as clockRing from '../../CuriousContraptions.web/wwwroot/clock-ring.js';
import * as eventRingCursor from '../../CuriousContraptions.web/wwwroot/event-ring-cursor.js';
import * as committedReadSlot from '../../CuriousContraptions.web/wwwroot/committed-read-slot.js';
import { AnimationOutputKind, NativeClockProfile, WorkshopRuntimeRole } from '../e2e/.wire/curious-contraptions/wire.js';
import { CommittedReadAdmission } from '../e2e/.enums/mirrored.js';

export interface AnimationImports { probe(bytes: Uint8Array): void; output(bytes: Uint8Array): void; qualified(): void; }
export interface Posted { failure?: boolean; animationOutput: Uint8Array; }
interface WorkerEvent { data: unknown; ports: readonly Pick<MessagePort, 'close'>[]; }
interface WorkerSelf { postMessage(value: Posted, transfer?: ArrayBuffer[]): void; close(): void; onmessage(event: WorkerEvent): void; }
const source = await readFile('CuriousContraptions.Animation.Worker/wwwroot/worker.js', 'utf8');
class ControlledPort {
    onmessage: ((event: WorkerEvent) => void) | null = null;
    closed = 0;
    start() {} close() { this.closed++; this.onmessage = null; }
}

// The Animation peer as the master expects it: requester role Animation at 56, master role Simulation at 60.
export const animationPeer = new Uint8Array(clockRing.PeerBytes);
new DataView(animationPeer.buffer).setUint32(56, WorkshopRuntimeRole.Animation, true);
new DataView(animationPeer.buffer).setUint32(60, WorkshopRuntimeRole.Simulation, true);

export async function animationWorker() {
    let imports!: AnimationImports, service!: () => void;
    let attachments = 0, closed = 0, browserControls = 0;
    class ObservedCursor extends eventRingCursor.EventRingCursor {
        override attach(buffer: SharedArrayBuffer) { super.attach(buffer); attachments++; }
    }
    const replies: Uint8Array[] = [], controls: Uint8Array[] = [], reads: Uint8Array[] = [], messages: Posted[] = [], deliveries: Uint8Array[] = [], channel = { port1: new ControlledPort() }, ring = clockRing.createClockRing();
    // Story 9A.23: the installed epoch the reader may consume, and the output produced from consumed events. EventRecords refuses a delivery of
    // another epoch exactly as WorkshopDeclaredPresentation.AcceptEvents does ("Foreign event ring epoch."), so a leak faults the worker.
    const installed = { epoch: 0 };
    // The admission the stand-in host returns for every committed read it is handed.
    const admission = { value: CommittedReadAdmission.Adopted as number };
    const waits: ReturnType<typeof clockRing.requestReply>[] = [];
    const host = {
        Bootstrap: () => {}, AnimationControl: () => { browserControls++; },
        Service: () => {
            // External host output carries its consumed-delivery count. Posted output proves
            // the worker services after delivery, including turns without a matching ring.
            const output = new Uint8Array(104), view = new DataView(output.buffer);
            view.setUint32(60, AnimationOutputKind.Acknowledgement, true);
            view.setBigUint64(40, BigInt(deliveries.length), true);
            imports.output(output);
        },
        Reply: (bytes: Uint8Array) => replies.push(bytes),
        ScheduleControl: (bytes: Uint8Array) => controls.push(bytes),
        CommittedRead: (bytes: Uint8Array) => { reads.push(bytes); return admission.value; },
        EventEpoch: () => installed.epoch.toString(), EventRecords: (bytes: Uint8Array) => {
            if (new DataView(bytes.buffer, bytes.byteOffset, 8).getBigUint64(0, true) !== BigInt(installed.epoch))
                throw new Error('Foreign event ring epoch.');
            deliveries.push(bytes);
        }
    };
    const runtime = {
        setModuleImports: (_: string, value: AnimationImports) => { imports = value; },
        getAssemblyExports: async () => ({ CuriousContraptions: { Animation: { Worker: { Program: host } } } }),
        getConfig: () => ({ mainAssemblyName: 'AnimationClockControl' })
    };
    const self: WorkerSelf = { onmessage: () => {}, postMessage: (value, transfer = []) => messages.push(structuredClone(value, { transfer })), close: () => { closed++; } };
    const context = vm.createContext({ self, Uint8Array, Float64Array, DataView, ArrayBuffer, MessagePort: ControlledPort, SharedArrayBuffer,
        Number, Error, Map, BigInt, console, setInterval: (callback: () => void) => { service = callback; return 1; }, clearInterval: () => {} });
    const module = new vm.SourceTextModule(source, { context });
    const synthetic = (names: string[], values: Record<string, unknown>) => new vm.SyntheticModule(names, function () { for (const name of names) this.setExport(name, values[name]); }, { context });
    await module.link(name => {
        if (name === './_framework/dotnet.js') return synthetic(['dotnet'], { dotnet: { withModuleConfig() { return this; }, create: async () => runtime } });
        if (name === '../native-clock.js') return synthetic(['admitNativeClock', 'nativeNow', 'nativeClockEvidence'],
            { admitNativeClock: async () => {}, nativeNow: () => 1, nativeClockEvidence: () => [NativeClockProfile.IsolatedWitnessedPerformanceNow, 1, 1, 1, .005, 1, 1] });
        if (name === '../clock-ring.js') return synthetic(['attachClockRing', 'requestReply'], { ...clockRing,
            // The worker's clock stands still here, so the short watch before the wait reads one that moves.
            requestReply: (clock: Parameters<typeof clockRing.requestReply>[0], role: WorkshopRuntimeRole, probe: Uint8Array) => {
                let watched = 1;
                const pending = clockRing.requestReply(clock, role, probe, () => (watched += 0.25)); waits.push(pending); return pending;
            } });
        if (name === '../event-ring-cursor.js') return synthetic(['EventRingCursor', 'eventDelivery'], { ...eventRingCursor, EventRingCursor: ObservedCursor });
        if (name === '../committed-read-slot.js') return synthetic(Object.keys(committedReadSlot), committedReadSlot);
        throw Error('Unexpected import ' + name);
    });
    await module.evaluate();
    self.onmessage({ data: { bootstrap: new Uint8Array(64), masterPort: channel.port1, clockRing: ring }, ports: [channel.port1] });
    const master = clockRing.attachClockRing(ring);
    const receive = (data: unknown, ports: readonly MessagePort[] = []) => self.onmessage({ data, ports });
    const masterMessage = channel.port1.onmessage;
    assert.ok(masterMessage);
    return {
        imports, replies, controls, reads, messages, receive, deliveries, installed, admission, turn: () => service(),
        get attachments() { return attachments; }, get closed() { return closed; }, get ownedClosed() { return channel.port1.closed; },
        get browserControls() { return browserControls; },
        send: (data: unknown, ports: readonly MessagePort[] = []) => masterMessage({ data, ports }),
        settled: () => Promise.all(waits),
        serve: () => clockRing.serveRequests(master, { [WorkshopRuntimeRole.Animation]: animationPeer }, () => 1_000_000n),
        close: () => channel.port1.close()
    };
}
