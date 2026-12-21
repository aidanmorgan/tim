interface AnimationImports { probe(bytes: Uint8Array): void; output(bytes: Uint8Array): void; qualified(): void; }
interface Posted { failure?: boolean; animationOutput: Uint8Array; }
interface WorkerSelf { postMessage(value: Posted, transfer?: ArrayBuffer[]): void; close(): void; onmessage(event: { data: unknown; ports: readonly MessagePort[] }): void; }
// Executes the shipped Animation transport with a managed export boundary, never a game solver.
import assert from 'node:assert/strict';
import test from 'node:test';
import vm from 'node:vm';
import { readFile } from 'node:fs/promises';
import { MessagePort, MessageChannel } from 'node:worker_threads';
import * as clockRing from '../../CuriousContraptions.web/wwwroot/clock-ring.js';
import * as eventRingCursor from '../../CuriousContraptions.web/wwwroot/event-ring-cursor.js';
import * as committedReadSlot from '../../CuriousContraptions.web/wwwroot/committed-read-slot.js';
import { AnimationOutputKind, NativeClockProfile } from '../e2e/.wire/curious-contraptions/wire.js';
import { CommittedReadAdmission } from '../e2e/.enums/mirrored.js';

test('every admitted target publishes its latest sample in order, holding one receipt, and a disposed worker publishes nothing', async () => {
    const source = await readFile('CuriousContraptions.Animation.Worker/wwwroot/worker.js', 'utf8');
    let imports!: AnimationImports, closed = false, controls = 0;
    const messages: Posted[] = [];
    const host = {
        OutputKinds: () => [AnimationOutputKind.Acknowledgement, AnimationOutputKind.Sample, AnimationOutputKind.Rejected, AnimationOutputKind.Geometry],
        ReadAdmissions: () => [CommittedReadAdmission.Adopted, CommittedReadAdmission.Held, CommittedReadAdmission.Superseded],
        Bootstrap: () => {}, AnimationControl: () => { controls++; }
    };
    // Story 9R.5b: the latest-sample table has no target capacity; this many targets is only the harness's population.
    const targets = 40;
    const runtime = {
        setModuleImports: (_: string, value: AnimationImports) => { imports = value; },
        getAssemblyExports: async () => ({ CuriousContraptions: { Animation: { Worker: { Program: host } } } }),
        getConfig: () => ({ mainAssemblyName: 'AnimationBoundaryControl' })
    };
    const self: WorkerSelf = { onmessage: () => {},
        postMessage: (value, transfer = []) => messages.push(structuredClone(value, { transfer })),
        close: () => { closed = true; }
    };
    const context = vm.createContext({ self, Uint8Array, Float64Array, DataView, ArrayBuffer, MessagePort, SharedArrayBuffer,
        Number, Error, Map, console, setInterval: () => 1, clearInterval: () => {} });
    const ring = new vm.SyntheticModule(['attachClockRing', 'requestReply'], function () {
        this.setExport('attachClockRing', clockRing.attachClockRing);
        this.setExport('requestReply', clockRing.requestReply);
    }, { context });
    const dotnet = new vm.SyntheticModule(['dotnet'], function () {
        this.setExport('dotnet', { create: async () => runtime });
    }, { context });
    const clock = new vm.SyntheticModule(['admitNativeClock', 'nativeNow', 'nativeClockEvidence'], function () {
        this.setExport('admitNativeClock', async () => {});
        this.setExport('nativeNow', () => 1);
        this.setExport('nativeClockEvidence', () => [NativeClockProfile.IsolatedWitnessedPerformanceNow, 1, 1, 1, .005, 1, 1]);
    }, { context });
    const cursor = new vm.SyntheticModule(['EventRingCursor', 'eventDelivery'], function () {
        this.setExport('EventRingCursor', eventRingCursor.EventRingCursor);
        this.setExport('eventDelivery', eventRingCursor.eventDelivery);
    }, { context });
    const readSlot = new vm.SyntheticModule(Object.keys(committedReadSlot), function () {
        for (const [key, value] of Object.entries(committedReadSlot)) this.setExport(key, value); }, { context });
    const module = new vm.SourceTextModule(source, { context });
    await module.link(name => {
        if (name === './_framework/dotnet.js') return dotnet;
        if (name === '../native-clock.js') return clock;
        if (name === '../clock-ring.js') return ring;
        if (name === '../event-ring-cursor.js') return cursor;
        if (name === '../committed-read-slot.js') return readSlot;
        throw Error('Unexpected import');
    });
    await module.evaluate();
    const channel = new MessageChannel();
    const receive = (data: unknown, ports: readonly MessagePort[] = []) => self.onmessage({ data, ports });
    receive({ bootstrap: new Uint8Array(64), masterPort: channel.port1, clockRing: clockRing.createClockRing() }, [channel.port1]);
    receive({ animationControl: new Uint8Array(104) });
    assert.equal(controls, 1, 'current renamed export is callable');
    function sample(target: number, pulse: number, generation = 1) {
        const geometry = target % 2 === 0;
        const bytes = new Uint8Array(geometry ? 128 + 12 * (target + 5) : 104), view = new DataView(bytes.buffer);
        if (geometry) view.setInt32(88, target + 5, true);
        view.setUint32(60, geometry ? AnimationOutputKind.Geometry : AnimationOutputKind.Sample, true); view.setBigUint64(64, BigInt(target), true);
        view.setBigUint64(32, BigInt(generation), true);
        view.setBigUint64(40, BigInt(pulse), true); return bytes;
    }
    imports.output(sample(1, 1)); // Hold its receipt while every admitted target publishes.
    for (let target = 1; target <= targets; target++) imports.output(sample(target, 2));
    for (let target = 1; target <= targets; target++) imports.output(sample(target, 3));
    assert.equal(messages.filter(value => value.animationOutput).length, 1);
    const first = messages.at(-1)!.animationOutput;
    receive({ animationAcknowledged: first });
    for (let target = 1; target <= targets; target++) {
        const current = messages.at(-1)!.animationOutput;
        const view = new DataView(current.buffer, current.byteOffset, current.byteLength);
        assert.equal(view.getBigUint64(64, true), BigInt(target));
        assert.equal(view.getUint32(60, true), target % 2 === 0 ? AnimationOutputKind.Geometry : AnimationOutputKind.Sample);
        assert.equal(current.byteLength, target % 2 === 0 ? 128 + 12 * (target + 5) : 104,
            'variable geometry payload remains complete through coalescing');
        assert.equal(view.getBigUint64(40, true), 3n, 'only latest per target survives');
        receive({ animationAcknowledged: current });
    }
    assert.equal(messages.filter(value => value.animationOutput).length, targets + 1);
    imports.output(sample(2, 4, 1)); // An old geometry sample is already in flight when Reset installs a new epoch.
    const retired = messages.at(-1)!.animationOutput;
    imports.output(sample(2, 5, 1));
    imports.output(sample(2, 1, 2));
    receive({ animationAcknowledged: retired });
    const installed = messages.at(-1)!.animationOutput;
    const identity = new DataView(installed.buffer, installed.byteOffset, installed.byteLength);
    assert.equal(identity.getBigUint64(32, true), 2n, 'latest current generation replaces queued retired geometry');
    assert.equal(identity.getBigUint64(40, true), 1n, 'a new generation need not exceed an old pulse ordinal');
    receive({ animationAcknowledged: installed });
    imports.output(sample(1, 4)); imports.output(sample(2, 4));
    receive({ dispose: true });
    const afterDispose = messages.length;
    imports.output(sample(3, 5)); imports.qualified();
    receive({ animationAcknowledged: messages.at(-1)!.animationOutput });
    assert.equal(messages.length, afterDispose); assert.equal(closed, true);
    channel.port2.close();
    console.log(JSON.stringify({ passed: true, targets, controls:
        ['unboundedTargets', 'heldReceipt', 'latestReplacement', 'orderedDrain', 'renamedControl', 'disposedLateOutput'] }));
});
