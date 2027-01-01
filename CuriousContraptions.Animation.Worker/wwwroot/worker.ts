declare const self: { postMessage(message: unknown, transfer?: Transferable[]): void; close(): void; onmessage: ((event: MessageEvent<unknown>) => void) | null; };
import { dotnet } from './_framework/dotnet.js';
import { EventRingCursor, eventDelivery } from '../event-ring-cursor.js';
import { TickRingReader } from '../tick-ring.js';

// A rejected module evaluation raises no error event on the page, so a runtime that cannot load reports itself, and what the cause is.
function loadFailed(error: unknown, cause: { fileFailure?: boolean; memoryFailure?: boolean }): never {
    self.postMessage({ failure: true, ...cause, detail: 'The animation could not load. ' + String(error) });
    self.close();
    throw error;
}
// The runtime loads its files and reserves the memory of its program. So a file is the cause, unless the browser refused the memory, which it says
// with a RangeError, or the program has itself stopped.
const runtimeFailed = (error: unknown) => loadFailed(error, error instanceof RangeError ? { memoryFailure: true }
    : { fileFailure: !(error instanceof WebAssembly.RuntimeError) });
// The loading screen shows how many files have arrived; the runtime finds its files as it loads, so there is no true total.
const runtime = await dotnet.withModuleConfig({ onDownloadResourceProgress: loaded => self.postMessage({ filesLoaded: loaded }) }).create().catch(runtimeFailed);
interface AnimationHost {
    Bootstrap(bytes: Uint8Array): void;
    ScheduleControl(bytes: Uint8Array): void;
    WantedTick(newest: number): number;
    CommittedRead(bytes: Uint8Array): void;
    EventEpoch(): string;
    EventRecords(bytes: Uint8Array): void;
    Service(): void;
    AnimationControl(bytes: Uint8Array): void;
}
/** What the page may send, and what the Simulation may send over the master port. Nothing is known of a value until this worker has looked at it. */
interface BrowserMessage { bootstrap?: unknown; masterPort?: unknown; animationControl?: unknown; dispose?: unknown }
interface MasterPortMessage { scheduleControl?: unknown; tickRing?: unknown; eventRing?: unknown }
interface AnimationExports { CuriousContraptions: { Animation: { Worker: { Program: AnimationHost } } } }
interface AnimationImports { observation(bytes: Uint8Array): void; now(): number; reply(bytes: Uint8Array): void; batch(bytes: Uint8Array): void; }
let host: AnimationHost;
let port: MessagePort | undefined;
let service: ReturnType<typeof setInterval> | undefined;
let disposed = false, bootstrapped = false;
// Story 9A.23: this worker's own cursor over the session event ring (the Simulation worker posts each ring on the master port).
const events = new EventRingCursor();
// ENGINE-ONE-TICK: the ring of committed ticks, which the Simulation worker posts on the master port.
const ticks = new TickRingReader();
// Well under the shortest animation pulse, 8.3 ms at 120 a second: a pulse's batch leaves soon after the tick it is made from.
const TurnMilliseconds = 4;
function closeOwned() {
    if (disposed) return;
    disposed = true;
    clearInterval(service); service = undefined;
    events.close();
    ticks.detach();
    if (port) { port.onmessage = null; port.close(); port = undefined; }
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
function post(name: 'animationBatch' | 'animationOutput', bytes: Uint8Array) {
    if (disposed) return;
    const value = new Uint8Array(bytes);
    self.postMessage({ [name]: value }, [value.buffer]);
}
/** One turn. The newest tick's number is taken before the events are read, so every event of the ticks evaluated here is already known. */
function turn() {
    const world = host.EventEpoch(), epoch = Number(world);
    const newest = ticks.newestTick(epoch);
    const read = events.read(BigInt(world));
    if (read.records.length !== 0 || read.skipped !== 0n) host.EventRecords(eventDelivery(read));
    if (newest !== undefined)
        for (let tick = host.WantedTick(newest); tick >= 0; tick = host.WantedTick(newest)) {
            const bytes = ticks.readTick(epoch, tick);
            // Overwritten meanwhile: this worker was held up for longer than the ring lasts, and the next turn starts from a newer tick.
            if (!bytes) break;
            host.CommittedRead(bytes);
        }
    host.Service();
}
runtime.setModuleImports<AnimationImports>('workshopAnimation', {
    observation(bytes) { const observation = new Uint8Array(bytes); self.postMessage({ observation }, [observation.buffer]); },
    now: () => performance.now(),
    reply(bytes) { post('animationOutput', bytes); },
    batch(bytes) { post('animationBatch', bytes); }
});
const exports = await runtime.getAssemblyExports<AnimationExports>(runtime.getConfig().mainAssemblyName).catch(runtimeFailed);
host = exports.CuriousContraptions.Animation.Worker.Program;
function browserMessage({ data, ports }: MessageEvent<unknown>) {
    if (data === null || typeof data !== 'object') throw new Error('Unsupported Animation browser envelope.');
    const message: BrowserMessage = data, boot = message.bootstrap instanceof Uint8Array;
    if (Object.keys(message).length !== (boot ? 2 : 1) || ports.length !== (boot ? 1 : 0))
        throw new Error('Unsupported Animation browser envelope.');
    return message;
}
function masterPortMessage({ data, ports }: MessageEvent<unknown>): MasterPortMessage {
    if (ports.length || data === null || typeof data !== 'object' || Object.keys(data).length !== 1)
        throw new Error('Unsupported Animation master-port envelope.');
    return data;
}
self.onmessage = event => {
    if (disposed) { closeUnownedPorts(event.ports); return; }
    try {
        const message = browserMessage(event);
        if (message.bootstrap instanceof Uint8Array) {
            const incomingPort = message.masterPort;
            if (!(incomingPort instanceof MessagePort) || event.ports[0] !== incomingPort)
                throw new Error('Animation bootstrap requires its owned master port.');
            if (bootstrapped) throw new Error('Duplicate Animation bootstrap.');
            host.Bootstrap(message.bootstrap);
            port = incomingPort;
            port.onmessage = incoming => {
                if (disposed) { closeUnownedPorts(incoming.ports); return; }
                try {
                    const envelope = masterPortMessage(incoming);
                    if (envelope.scheduleControl instanceof Uint8Array) {
                        // The ticks up to a Pause or the end of a Run are in the ring before the message that tells of it. They come first.
                        turn();
                        host.ScheduleControl(envelope.scheduleControl);
                    }
                    else if (envelope.tickRing instanceof SharedArrayBuffer)
                        ticks.attach(envelope.tickRing);
                    else if (envelope.eventRing instanceof SharedArrayBuffer)
                        events.attach(envelope.eventRing);
                    else throw new Error('Unsupported Animation master-port envelope.');
                } catch (error) {
                    closeUnownedPorts(incoming.ports);
                    fail(error);
                }
            };
            port.start(); bootstrapped = true;
            // The timer only wakes the worker: the ticks in the ring say which pulses are due.
            service = setInterval(() => { try { turn(); } catch (error) { fail(error); } }, TurnMilliseconds);
            self.postMessage({ ready: true });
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
