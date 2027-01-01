import * as tickRing from '../../CuriousContraptions.web/wwwroot/tick-ring.js';
import assert from 'node:assert/strict';
import fs from 'node:fs/promises';
import vm from 'node:vm';
import { EventRingCursor, eventDelivery } from '../../CuriousContraptions.web/wwwroot/event-ring-cursor.js';
import { HarnessPort } from './harness-port.js';
import { present } from '../present.js';
import { realmExports } from './realm-exports.js';
import { WorkshopCaptureMode } from '../e2e/.wire/curious-contraptions/wire.js';
import type * as ClientModule from '../../CuriousContraptions.web/wwwroot/workshop-client.js';

const clientExports = ['create', 'dispose', 'status', 'readEvents', 'openObservationEvents', 'readObservationEvents', 'closeObservationEvents',
    'eventBytes', 'newestTick', 'readTick', 'send', 'acknowledgement', 'completeAcknowledgement'] as const;
interface PlatformConnection {
    bootstrap: Uint8Array;
    toWorker: (data: object) => void;
    schedule: (control: Uint8Array) => void;
}
class Channel { port1 = new HarnessPort(); port2 = new HarnessPort(); }
type ClientApi = Pick<typeof ClientModule, typeof clientExports[number]>;
export interface PageClientHarness {
    api: ClientApi; id: number;
    deliver: (data: unknown) => void;
    deliverEvents: (buffer: SharedArrayBuffer) => void;
    dispose: () => void;
}
/** What the page's client imports. The start of the page is not under test here. */
function clientImports(specifier: string): Record<string, unknown> {
    if (specifier.includes('tick-ring')) return tickRing;
    if (specifier.includes('event-ring-cursor')) return { EventRingCursor, eventDelivery };
    return { FileError: class extends Error {}, MemoryError: class extends Error {}, requireIsolation: () => {}, watchIsolation: () => () => {}, isolationQualified: () => {},
        stopIsolation: () => {}, reportStage: () => {} };
}
export async function pageClient(connection?: PlatformConnection): Promise<PageClientHarness> {
    const workers: PlatformWorker[] = [];
    class PlatformWorker {
        onmessage: ((event: { data: unknown }) => void) | null = null;
        onerror: ((event: { message: string }) => void) | null = null;
        readonly animation: boolean;
        constructor(url: URL) {
            this.animation = url.pathname.includes('/animation/');
            workers.push(this);
            queueMicrotask(() => this.emit({ awaitingBootstrap: true }));
        }
        emit(data: unknown): void { this.onmessage?.({ data }); }
        postMessage(data: unknown): void {
            assert.ok(data !== null && typeof data === 'object');
            if ('bootstrap' in data) {
                queueMicrotask(() => this.emit(this.animation ? { ready: true } : { ready: true, captureMode: WorkshopCaptureMode.Production }));
            } else if (!this.animation && !('animationPort' in data)) connection?.toWorker(data);
        }
        terminate(): void {}
    }
    const context = vm.createContext({ console, Uint8Array, Float32Array, Float64Array, SharedArrayBuffer,
        BigInt64Array, DataView, Atomics, URL, MessageChannel: Channel, Worker: PlatformWorker,
        document: { baseURI: 'https://example.test/', hidden: false }, performance, setTimeout, clearTimeout, setInterval, clearInterval });
    const source = await fs.readFile('CuriousContraptions.web/wwwroot/workshop-client.js', 'utf8');
    const module = new vm.SourceTextModule(source, { context });
    await module.link(specifier => {
        const exports = clientImports(specifier);
        return new vm.SyntheticModule(Object.keys(exports), function setExports() {
            for (const [key, value] of Object.entries(exports)) this.setExport(key, value);
        }, { context });
    });
    await module.evaluate();
    const api = realmExports<ClientApi>(module.namespace, clientExports);
    const id: number = await api.create(connection?.bootstrap ?? new Uint8Array(16).fill(1),
        WorkshopCaptureMode.Production, false, () => {},
        () => connection?.schedule(api.eventBytes(id)), () => {}, () => {}, () => {}, () => {}, () => {}, () => {});
    const simulation = present(workers.find(worker => !worker.animation));
    return { api, id, deliver(data: unknown): void { simulation.emit(data); },
        deliverEvents(buffer: SharedArrayBuffer): void { simulation.emit({ eventRing: buffer }); },
        dispose(): void { api.dispose(id); } };
}
