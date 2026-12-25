declare const self: { postMessage(message: unknown, transfer?: Transferable[]): void; close(): void; onmessage: ((event: MessageEvent<unknown>) => void) | null; };
import { dotnet } from './_framework/dotnet.js';
import { admitNativeClock, nativeNow, nativeClockEvidence } from '../native-clock.js';
import { attachClockRing, requestReply } from '../clock-ring.js';
// Generated const enums (schema and [MirroredToTypeScript]): their members are inlined, so this shipped module keeps no runtime
// import.
import { AnimationOutputKind, WorkshopRuntimeRole } from '../../tools/e2e/.wire/curious-contraptions/wire.js';
import { CommittedReadAdmission } from '../../tools/e2e/.enums/mirrored.js';
import { EventRingCursor, eventDelivery } from '../event-ring-cursor.js';
import { CommittedReadSlotReader } from '../committed-read-slot.js';

// A rejected module evaluation raises no error event on the page, so a runtime that cannot load reports itself, and what the cause is.
function loadFailed(error: unknown, cause: { fileFailure?: boolean; memoryFailure?: boolean } = {}): never {
    self.postMessage({ failure: true, ...cause, detail: 'The animation could not load. ' + String(error) });
    self.close();
    throw error;
}
// The runtime loads its files and reserves the memory of its program. So a file is the cause, unless the browser refused the memory, which it says
// with a RangeError, or the program has itself stopped.
const runtimeFailed = (error: unknown) => loadFailed(error, error instanceof RangeError ? { memoryFailure: true }
    : { fileFailure: !(error instanceof WebAssembly.RuntimeError) });
await admitNativeClock().catch(error => loadFailed(error));
// The loading screen shows how many files have arrived; the runtime finds its files as it loads, so there is no true total.
const runtime = await dotnet.withModuleConfig({ onDownloadResourceProgress: loaded => self.postMessage({ filesLoaded: loaded }) }).create().catch(runtimeFailed);
interface AnimationHost {
    Reply(bytes: Uint8Array, now: number): void;
    Bootstrap(bytes: Uint8Array): void;
    ScheduleControl(bytes: Uint8Array): void;
    CommittedRead(bytes: Uint8Array): number;
    EventEpoch(): string;
    EventRecords(bytes: Uint8Array): void;
    Service(): void;
    AnimationControl(bytes: Uint8Array): void;
}
interface AnimationExports { CuriousContraptions: { Animation: { Worker: { Program: AnimationHost } } } }
interface AnimationImports { observation(bytes: Uint8Array): void; now(): number; probe(bytes: Uint8Array): void; output(bytes: Uint8Array): void; qualified(): void; }
let host: AnimationHost;
let port: MessagePort | undefined, clock: ReturnType<typeof attachClockRing> | undefined;
let service: ReturnType<typeof setInterval> | undefined;
let disposed = false, bootstrapped = false, qualified = false;
// Story 9A.23: this worker's own cursor over the session event ring (the Simulation worker posts each ring on the master port).
let events: EventRingCursor | undefined = new EventRingCursor();
// ENGINE-ONE-WAY-INSTALL D5: the latest-read slot the Simulation worker posts on the master port. Each Service turn offers its newest
// unoffered read; a read held for a pending install is offered again only after the next schedule control.
const reads = new CommittedReadSlotReader();
let offeredPublication = 0n, readHeld = false;
// The latest sample per target: one entry per animated target of the machine, with no fixed target capacity (Story 9R.5b).
let pendingSample: Uint8Array | undefined;
const latestSamples = new Map<bigint, Uint8Array<ArrayBuffer>>();
function closeOwned() {
    if (disposed) return;
    disposed = true;
    latestSamples.clear(); pendingSample = undefined;
    clearInterval(service); service = undefined;
    events = undefined;
    if (port) { port.onmessage = null; port.close(); port = undefined; }
    clock = undefined;
}
function closeUnownedPorts(ports: readonly MessagePort[]) {
    for (const incoming of ports) if (incoming !== port) incoming.close();
}
function fail(error: unknown) {
    if (disposed) return;
    closeOwned();
    try { self.postMessage({ failure: true, detail: String(error) }); }
    finally { self.close(); }
}
// The ring is the worker's only clock authority; closeOwned detaches it, so a retired worker can never probe it again.
function requireClock() {
    if (!clock) throw new Error('Animation clock ring is retired.');
    return clock;
}
function flushSample() {
    if (pendingSample || latestSamples.size === 0) return;
    const [target, value] = latestSamples.entries().next().value!;
    latestSamples.delete(target);
    pendingSample = value.slice();
    self.postMessage({ animationOutput: value }, [value.buffer]);
}
function offerNewestRead() {
    if (readHeld) return;
    const read = reads.newest(offeredPublication);
    if (!read) return;
    const admission = host.CommittedRead(read.bytes);
    if (admission === CommittedReadAdmission.Held) readHeld = true;
    else if (admission === CommittedReadAdmission.Adopted || admission === CommittedReadAdmission.Superseded) offeredPublication = read.publication;
    else throw new Error('Unknown committed read admission.');
}
runtime.setModuleImports<AnimationImports>('workshopAnimation', {
    observation(bytes) { const observation = new Uint8Array(bytes); self.postMessage({ observation }, [observation.buffer]); },
    now: nativeNow,
    probe(bytes) {
        // The Simulation-owned clock master answers through the clock ring; the reply is received when its answer is seen.
        requestReply(requireClock(), WorkshopRuntimeRole.Animation, new Uint8Array(bytes), nativeNow).then(reply => {
            if (!reply || disposed) return;
            try { host.Reply(reply.bytes, reply.received); } catch (error) { fail(error); }
        }, error => { if (!disposed) fail(error); });
    },
    output(bytes) {
        if (disposed) return;
        const value = new Uint8Array(bytes);
        const kind = new DataView(value.buffer).getUint32(60, true);
        if (kind === AnimationOutputKind.Sample || kind === AnimationOutputKind.Geometry) {
            const target = new DataView(value.buffer).getBigUint64(64, true);
            latestSamples.set(target, value); flushSample();
        }
        else if (kind === AnimationOutputKind.Acknowledgement || kind === AnimationOutputKind.Rejected)
            self.postMessage({ animationOutput: value }, [value.buffer]);
        else throw new Error('Unknown Animation output kind.');
    },
    qualified() {
        if (disposed) return;
        if (!qualified) { qualified = true; self.postMessage({ qualified: true }); }
    }
});
const exports = await runtime.getAssemblyExports<AnimationExports>(runtime.getConfig().mainAssemblyName).catch(runtimeFailed);
host = exports.CuriousContraptions.Animation.Worker.Program;
self.onmessage = event => {
    if (disposed) { closeUnownedPorts(event.ports); return; }
    try {
        const message = event.data as Record<string, unknown> | null;
        const boot = message?.bootstrap instanceof Uint8Array;
        if (!message || typeof message !== 'object' || Object.keys(message).length !== (boot ? 3 : 1) ||
            event.ports.length !== (boot ? 1 : 0))
            throw new Error('Unsupported Animation browser envelope.');
        if (message.bootstrap instanceof Uint8Array) {
            const incomingPort = message.masterPort;
            if (!(incomingPort instanceof MessagePort) || event.ports[0] !== incomingPort)
                throw new Error('Animation bootstrap requires its owned master port.');
            if (bootstrapped) throw new Error('Duplicate Animation bootstrap.');
            const ownedClock = attachClockRing(message.clockRing);
            host.Bootstrap(message.bootstrap);
            port = incomingPort; clock = ownedClock;
            port.onmessage = incoming => {
                if (disposed) { closeUnownedPorts(incoming.ports); return; }
                try {
                    const envelope = incoming.data as Record<string, unknown>;
                    if (incoming.ports.length || !envelope || typeof envelope !== 'object' || Object.keys(envelope).length !== 1)
                        throw new Error('Unsupported Animation master-port envelope.');
                    if (envelope.scheduleControl instanceof Uint8Array) {
                        host.ScheduleControl(envelope.scheduleControl);
                        readHeld = false;
                    } else if (envelope.committedReadSlot instanceof SharedArrayBuffer)
                        reads.attach(envelope.committedReadSlot);
                    else if (envelope.eventRing instanceof SharedArrayBuffer)
                        events!.attach(envelope.eventRing);
                    else throw new Error('Unsupported Animation master-port envelope.');
                } catch (error) {
                    closeUnownedPorts(incoming.ports);
                    fail(error);
                }
            };
            port.start(); bootstrapped = true;
            // Wakeups only service the absolute master-derived ordinal; they are not a clock authority. A missing master
            // reply never faults the session: the mapping recalibrates as counted telemetry (Story 9.4b).
            service = setInterval(() => {
                try {
                    // Each turn first offers the newest committed read, then takes the records committed since this worker's cursor,
                    // for the installed world only.
                    offerNewestRead();
                    const read = events!.read(BigInt(host.EventEpoch()));
                    if (read.records.length !== 0 || read.skipped !== 0n) host.EventRecords(eventDelivery(read));
                    host.Service();
                } catch (error) { fail(error); }
            }, 1);
            const nativeClock = new Float64Array(nativeClockEvidence());
            self.postMessage({ ready: true, nativeClock }, [nativeClock.buffer]);
        } else if (message.animationAcknowledged instanceof Uint8Array) {
            const receipt = message.animationAcknowledged;
            if (!pendingSample || receipt.length !== pendingSample.length ||
                !receipt.every((value, index) => value === pendingSample![index]))
                throw new Error('Foreign Animation publication receipt.');
            pendingSample = undefined; flushSample();
        } else if (message.animationControl instanceof Uint8Array && bootstrapped) {
            host.AnimationControl(message.animationControl);
        } else if (message.dispose === true) {
            closeOwned(); self.close();
        } else throw new Error('Unsupported Animation browser envelope.');
    } catch (error) {
        closeUnownedPorts(event.ports);
        fail(error);
    }
};
self.postMessage({ awaitingBootstrap: true });
