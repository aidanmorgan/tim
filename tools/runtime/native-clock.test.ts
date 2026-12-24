// The shipped native clock over a scripted performance.now(): a busy device starts, and only a clock that is unusable is refused.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import vm from 'node:vm';

type NativeClock = typeof import('../../CuriousContraptions.web/wwwroot/native-clock.js');
const source = readFileSync('CuriousContraptions.web/wwwroot/native-clock.js', 'utf8');

/** `step` is how long each reading takes; the clock shows it in whole steps of `resolution`, all in milliseconds. */
interface Device { step: (reading: number) => number; resolution: number; }
const steady = (milliseconds: number) => () => milliseconds;
/** A busy device: no two readings take quite the same time. */
const uneven = (milliseconds: number) => (reading: number) => milliseconds * (1 + (reading * reading % 11) / 10);
async function clock(device: Device) {
    let elapsed = 0, reads = 0;
    const context = vm.createContext({ isSecureContext: true, crossOriginIsolated: true, navigator: {}, console: { info() {} },
        performance: { now: () => { elapsed += device.step(++reads); return Math.floor(elapsed / device.resolution) * device.resolution; } },
        setTimeout: (callback: () => void) => queueMicrotask(callback) });
    const module = new vm.SourceTextModule(source, { context });
    await module.link(() => { throw new Error('Unexpected native clock import.'); });
    await module.evaluate();
    return { api: module.namespace as unknown as NativeClock, pass: (milliseconds: number) => { elapsed += milliseconds; },
        elapsed: () => elapsed, reads: () => reads };
}

test('a busy device whose every reading is slow still starts', async () => {
    const h = await clock({ step: uneven(0.05), resolution: 0.005 });
    await h.api.admitNativeClock();
    assert.ok(h.elapsed() < 100, 'a tenth of a second is no wait'); assert.ok(h.api.nativeNow() > 0);
});
// Defect: a clock that can never serve the game is taken for a busy device, and the start waits for ever.
for (const [name, step] of [['much faster than its steps', steady(0.0001)], ['about as fast as its steps', steady(0.015)], ['slower than its steps', uneven(0.025)]] as const)
    test(`a clock with steps of 20 microseconds is refused when it is read ${name}`, async () => {
        const h = await clock({ step, resolution: 0.02 });
        await assert.rejects(h.api.admitNativeClock(), /Unsupported native clock: its steps are too coarse/);
        assert.ok(h.elapsed() < 1000, 'the player reads the reason within a second');
    });
// Defect: on a busy computer each check of the clock takes most of the time that the machine needs to run.
test('a device that becomes busy while the game runs keeps its clock, and a check hardly takes any time', async () => {
    const device: Device = { step: steady(0.001), resolution: 0.005 }, h = await clock(device);
    await h.api.admitNativeClock();
    for (const step of [uneven(0.05), steady(0.05)]) { // each reading takes 50 microseconds or more
        device.step = step;
        for (let check = 0; check < 100; check++) {
            h.pass(251);
            const before = h.elapsed(); h.api.nativeNow();
            assert.ok(h.elapsed() - before < 5, 'a check stays within a frame');
            const after = h.elapsed(), reads = h.reads(); let uses = 0;
            while (h.elapsed() - after < 200) { h.pass(9.95); h.api.nativeNow(); uses++; }
            assert.equal(h.reads() - reads, uses, 'between two checks each use reads the clock once');
        }
    }
});
test('a clock whose steps become too coarse while the game runs is refused', async () => {
    const device: Device = { step: steady(0.001), resolution: 0.005 }, h = await clock(device);
    await h.api.admitNativeClock();
    device.resolution = 0.1;
    assert.throws(() => { for (let check = 0; check < 200; check++) { h.pass(251); h.api.nativeNow(); } }, /its steps are too coarse/);
});
