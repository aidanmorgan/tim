// The shipped worker.js of each runtime, whose .NET runtime does not load. The page sees no error event for a rejected module
// evaluation, so a worker that says nothing leaves the player on the loading screen.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import vm from 'node:vm';
import * as clockRing from '../../CuriousContraptions.web/wwwroot/clock-ring.js';
import * as eventRingCursor from '../../CuriousContraptions.web/wwwroot/event-ring-cursor.js';
import * as tickRing from '../../CuriousContraptions.web/wwwroot/tick-ring.js';

enum LoadStep { NativeClock, Runtime, Exports }

async function load(path: string, failing: LoadStep) {
    const posted: { failure?: boolean; detail?: string }[] = [];
    let closed = 0;
    const cause = new Error('dotnet.native.wasm could not be downloaded');
    const step = async (current: LoadStep) => { if (current === failing) throw cause; };
    const runtime = {
        setModuleImports() {}, getConfig: () => ({ mainAssemblyName: 'WorkerLoad' }),
        getAssemblyExports: () => step(LoadStep.Exports)
    };
    const context = vm.createContext({
        self: { onmessage: null, postMessage(message: { failure?: boolean; detail?: string }) { posted.push(message); }, close() { closed++; } },
        MessageChannel: class { port1 = {}; port2 = {}; }, SharedArrayBuffer, Atomics, performance, clearInterval, clearTimeout
    });
    const modules: Record<string, Record<string, unknown>> = {
        './_framework/dotnet.js': { dotnet: { withModuleConfig() { return this; }, create: async () => { await step(LoadStep.Runtime); return runtime; } } },
        '../native-clock.js': { admitNativeClock: () => step(LoadStep.NativeClock), nativeNow: () => 0, nativeClockEvidence: () => [] },
        '../tick-ring.js': tickRing, '../clock-ring.js': clockRing, '../event-ring-cursor.js': eventRingCursor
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
        });
