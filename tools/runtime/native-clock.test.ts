// The shipped native clock over a scripted performance.now(): a busy device waits, and only a clock that is unusable is refused.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import vm from 'node:vm';

type NativeClock = typeof import('../../CuriousContraptions.web/wwwroot/native-clock.js');
const source = readFileSync('CuriousContraptions.web/wwwroot/native-clock.js', 'utf8');

/** `step` is how far the clock moves for each reading; `resolution` is the step the browser rounds it to. */
async function clock(device: { step: number; resolution: number }) {
    let elapsed = 0, turns = 0;
    const context = vm.createContext({ isSecureContext: true, crossOriginIsolated: true, navigator: {}, console: { info() {} },
        performance: { now: () => { elapsed += device.step; return Math.floor(elapsed / device.resolution) * device.resolution; } },
        setTimeout: (callback: () => void) => { if (++turns === 1000) device.step = 0.001; queueMicrotask(callback); } });
    const module = new vm.SourceTextModule(source, { context });
    await module.link(() => { throw new Error('Unexpected native clock import.'); });
    await module.evaluate();
    return { api: module.namespace as unknown as NativeClock, turns: () => turns, pass: (milliseconds: number) => { elapsed += milliseconds; } };
}

test('a device too busy to take two close readings waits, and starts when it is free', async () => {
    const h = await clock({ step: 0.05, resolution: 0.005 });
    await h.api.admitNativeClock();
    assert.equal(h.turns(), 1000); assert.ok(h.api.nativeNow() > 0);
});
test('a clock with steps too coarse for the game is refused at once', async () => {
    const h = await clock({ step: 0.001, resolution: 0.1 });
    await assert.rejects(h.api.admitNativeClock(), /Unsupported native clock: its steps are too coarse/);
    assert.equal(h.turns(), 0);
});
test('a device that becomes busy while the game runs keeps its clock', async () => {
    const device = { step: 0.001, resolution: 0.005 }, h = await clock(device);
    await h.api.admitNativeClock();
    device.step = 0.05; h.pass(1000);
    const first = h.api.nativeNow(), second = h.api.nativeNow();
    assert.ok(first > 1000 && second > first);
});
