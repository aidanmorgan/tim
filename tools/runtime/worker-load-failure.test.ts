// The shipped worker.js of each runtime, whose .NET runtime does not load. The page sees no error event for a rejected module
// evaluation, so a worker that says nothing leaves the player on the loading screen.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import vm from 'node:vm';
import * as poseRing from '../../CuriousContraptions.web/wwwroot/pose-ring.js';
import * as clockRing from '../../CuriousContraptions.web/wwwroot/clock-ring.js';
import * as eventRingCursor from '../../CuriousContraptions.web/wwwroot/event-ring-cursor.js';
import * as committedReadSlot from '../../CuriousContraptions.web/wwwroot/committed-read-slot.js';

enum LoadStep { NativeClock, Runtime, Exports }

/** What a worker posts of its failure. */
interface Posted { failure?: boolean; fileFailure?: boolean; memoryFailure?: boolean; detail?: string }
const lostFile = new Error('dotnet.native.wasm could not be downloaded');

async function load(path: string, failing: LoadStep, cause: Error = lostFile) {
    const posted: Posted[] = [];
    let closed = 0;
    const step = async (current: LoadStep) => { if (current === failing) throw cause; };
    const runtime = {
        setModuleImports() {}, getConfig: () => ({ mainAssemblyName: 'WorkerLoad' }),
        getAssemblyExports: () => step(LoadStep.Exports)
    };
    const context = vm.createContext({
        self: { onmessage: null, postMessage(message: Posted) { posted.push(message); }, close() { closed++; } },
        MessageChannel: class { port1 = {}; port2 = {}; }, SharedArrayBuffer, Atomics, RangeError, WebAssembly, performance, clearInterval, clearTimeout
    });
    const modules: Record<string, Record<string, unknown>> = {
        './_framework/dotnet.js': { dotnet: { withModuleConfig() { return this; }, create: async () => { await step(LoadStep.Runtime); return runtime; } } },
        '../native-clock.js': { admitNativeClock: () => step(LoadStep.NativeClock), nativeNow: () => 0, nativeClockEvidence: () => [] },
        '../pose-ring.js': poseRing, '../clock-ring.js': clockRing, '../event-ring-cursor.js': eventRingCursor,
        '../committed-read-slot.js': committedReadSlot
    };
    const worker = new vm.SourceTextModule(readFileSync(path, 'utf8'), { context });
    await worker.link(name => {
        const values = modules[name];
        if (!values) throw new Error('Unexpected worker import ' + name);
        return new vm.SyntheticModule(Object.keys(values), function () {
            for (const [key, value] of Object.entries(values)) this.setExport(key, value);
        }, { context });
    });
    await assert.rejects(worker.evaluate(), cause);
    return { posted, closed, cause };
}

for (const [path, steps] of [['CuriousContraptions.Simulation/wwwroot/worker.js', [LoadStep.NativeClock, LoadStep.Runtime, LoadStep.Exports]],
    ['CuriousContraptions.Animation.Worker/wwwroot/worker.js', [LoadStep.NativeClock, LoadStep.Runtime, LoadStep.Exports]],
    ['CuriousContraptions.Simulation/wwwroot/clock-master.js', [LoadStep.NativeClock]]] as const)
    for (const failing of steps)
        test(`${path} tells the page when it cannot load (${LoadStep[failing]})`, async () => {
            const { posted, closed, cause } = await load(path, failing);
            assert.equal(posted.length, 1);
            assert.equal(posted[0].failure, true);
            assert.ok(posted[0].detail?.includes(cause.message));
            assert.equal(closed, 1);
            // Defect: a refused clock is taken for a missing file, or a missing file for a refusal, and the player gets the wrong advice.
            assert.equal(posted[0].fileFailure === true, failing !== LoadStep.NativeClock);
            assert.notEqual(posted[0].memoryFailure, true);
        });

// Defect: a device without enough memory, or a program that has itself stopped, is taken for a missing file.
for (const path of ['CuriousContraptions.Simulation/wwwroot/worker.js', 'CuriousContraptions.Animation.Worker/wwwroot/worker.js'])
    for (const [name, cause, memory] of [['the memory that the browser refuses', new RangeError('Out of memory'), true],
        ['its program that has stopped', new WebAssembly.RuntimeError('unreachable'), false]] as const)
        test(`${path} does not call ${name} a missing file`, async () => {
            const { posted } = await load(path, LoadStep.Runtime, cause);
            assert.equal(posted[0].failure, true); assert.notEqual(posted[0].fileFailure, true);
            assert.equal(posted[0].memoryFailure === true, memory);
        });
