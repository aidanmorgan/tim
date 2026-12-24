// The shipped native clock over a scripted performance.now(): a busy device waits, and only a clock that is unusable is refused.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import vm from 'node:vm';

type NativeClock = typeof import('../../CuriousContraptions.web/wwwroot/native-clock.js');
const source = readFileSync('CuriousContraptions.web/wwwroot/native-clock.js', 'utf8');

/** `step` is how far the clock moves for each reading; `resolution` is the step the browser rounds it to. */
async function clock(device: { step: number; resolution: number }) {
    let elapsed = 0, turns = 0, reads = 0;
    const context = vm.createContext({ isSecureContext: true, crossOriginIsolated: true, navigator: {}, console: { info() {} },
        performance: { now: () => { reads++; elapsed += device.step; return Math.floor(elapsed / device.resolution) * device.resolution; } },
        setTimeout: (callback: () => void) => { if (++turns === 1000) device.step = 0.001; queueMicrotask(callback); } });
    const module = new vm.SourceTextModule(source, { context });
    await module.link(() => { throw new Error('Unexpected native clock import.'); });
    await module.evaluate();
    return { api: module.namespace as unknown as NativeClock, turns: () => turns, pass: (milliseconds: number) => { elapsed += milliseconds; },
        elapsed: () => elapsed, reads: () => reads, resetReads: () => { reads = 0; } };
}

test('a device too busy to take two close readings waits, and starts when it is free', async () => {
    const h = await clock({ step: 0.05, resolution: 0.005 });
    await h.api.admitNativeClock();
    assert.equal(h.turns(), 1000); assert.ok(h.api.nativeNow() > 0);
});
// Defect: a clock that can never serve the game is taken for a busy device, and the start waits for ever.
test('a clock with steps too coarse for the game is refused within a moment', async () => {
    const h = await clock({ step: 0.001, resolution: 0.1 });
    await assert.rejects(h.api.admitNativeClock(), /Unsupported native clock: its steps are too coarse/);
    assert.ok(h.elapsed() < 100, 'a tenth of a second is no wait');
});
// Defect: on a busy computer each check of the clock takes most of the time that the machine needs to run.
test('a device that becomes busy while the game runs keeps its clock, and a check hardly takes any time', async () => {
    const device = { step: 0.001, resolution: 0.005 }, h = await clock(device);
    await h.api.admitNativeClock();
    device.step = 0.05; // every reading takes 50 microseconds
    for (let check = 0; check < 200; check++) {
        h.pass(251);
        const before = h.elapsed(); h.api.nativeNow();
        assert.ok(h.elapsed() - before < 5, 'a check stays within a frame');
        const after = h.elapsed();
        while (h.elapsed() - after < 200) h.pass(9.95), h.api.nativeNow();
        assert.ok(h.reads() < 100, 'between two checks each use reads the clock once');
        h.resetReads();
    }
});
test('a clock whose steps become too coarse while the game runs is refused', async () => {
    const device = { step: 0.001, resolution: 0.005 }, h = await clock(device);
    await h.api.admitNativeClock();
    device.resolution = 0.1;
    assert.throws(() => { for (let check = 0; check < 200; check++) { h.pass(251); h.api.nativeNow(); } }, /its steps are too coarse/);
});
