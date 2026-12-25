import vm from 'node:vm';
import { readFileSync } from 'node:fs';
import { pathToFileURL } from 'node:url';
// Story 9.4b R5/P10 and Murdoch-2 H1/M1/M2: the session clock ring, its master-side reply checks (the JS port
// of WorkshopClockWire.EncodeReply), the Simulation heartbeat and the Simulation's derivation exchange, slew and
// re-derivation. The peer, probe and reply bytes follow WorkshopClockWire exactly (bytes 0..3 of a peer are zero padding); the
// managed decoder (DecodeReply) consumes these replies in every Chrome suite, and WorkshopWireTests pins the same layout
// on the C# side. WorkshopClockDerivationTests decide drift natively; this file proves the ring mechanics they rely on.
import assert from 'node:assert/strict';
import test, { after } from 'node:test';
import { Worker } from 'node:worker_threads';
import * as clockRing from '../../CuriousContraptions.web/wwwroot/clock-ring.js';
import { ClockDerivationOutcome, NativeClockProfile, WorkshopRuntimeRole } from '../e2e/.wire/curious-contraptions/wire.js';

const { ProbeBytes, ReplyBytes } = clockRing;
async function controlledClock(overrides: PropertyDescriptorMap) {
    const context = vm.createContext({ SharedArrayBuffer, ArrayBuffer, Uint8Array, Int32Array, BigInt64Array, DataView,
        Atomics: Object.create(Atomics, overrides) });
    const module = new vm.SourceTextModule(readFileSync('CuriousContraptions.web/wwwroot/clock-ring.js', 'utf8'), { context });
    await module.link(() => { throw Error('Unexpected clock import'); }); await module.evaluate();
    return module.namespace as unknown as typeof clockRing;
}

// A pending Atomics.waitAsync is not a handle that keeps a Node process alive, so a test awaiting a ring reply with no other
// pending work could end with the process instead of with the reply's timeout or answer. A page's event loop always runs the
// wait to its end; the harness holds the loop open the same way until every test has finished.
const keepAlive = setInterval(() => {}, 60_000);
after(() => clearInterval(keepAlive));

function peer(role: WorkshopRuntimeRole, origin = 1_000_000n) {
    const bytes = new Uint8Array(64), view = new DataView(bytes.buffer);
    view.setUint32(4, NativeClockProfile.IsolatedWitnessedPerformanceNow, true); // bytes 0..3: zero padding
    for (let i = 0; i < 16; i++) bytes[8 + i] = i + 1;            // session
    view.setBigUint64(24, 1n, true); view.setBigInt64(32, origin, true);
    view.setBigUint64(40, 1n, true); view.setBigUint64(48, 100_000n, true);
    view.setUint32(56, role, true); view.setUint32(60, WorkshopRuntimeRole.Simulation, true);
    return bytes;
}
function probe(owner: Uint8Array, sequence = 7n, sent = 2_000_000n) {
    const bytes = new Uint8Array(ProbeBytes), view = new DataView(bytes.buffer);
    bytes.set(owner, 0); view.setBigUint64(64, sequence, true); view.setBigInt64(72, sent, true);
    return bytes;
}
function assertProbe(reply: Uint8Array, role: WorkshopRuntimeRole, sequence: bigint) {
    const view = new DataView(reply.buffer, reply.byteOffset, reply.byteLength);
    assert.equal(view.getUint32(0, true), 0);
    assert.equal(view.getUint32(4, true), NativeClockProfile.IsolatedWitnessedPerformanceNow);
    assert.equal(view.getBigUint64(8, true), 0x0807060504030201n);
    assert.equal(view.getBigUint64(16, true), 0x100f0e0d0c0b0a09n);
    assert.equal(view.getBigUint64(24, true), 1n);
    assert.equal(view.getBigInt64(32, true), 1_000_000n);
    assert.equal(view.getBigUint64(40, true), 1n);
    assert.equal(view.getBigUint64(48, true), 100_000n);
    assert.equal(view.getUint32(56, true), role);
    assert.equal(view.getUint32(60, true), WorkshopRuntimeRole.Simulation);
    assert.equal(view.getBigUint64(64, true), sequence);
    assert.equal(view.getBigInt64(72, true), 2_000_000n);
}
/** A native clock that moves with every reading, as a real one does: its first reading is `at` milliseconds. */
const ticking = (at = 1.5, step = 0.25) => { let next = at - step; return () => (next += step); };
/** One probe and the bytes of its answer. */
const ask = (clock: ReturnType<typeof clockRing.attachClockRing>, role: WorkshopRuntimeRole, asked: Uint8Array) =>
    clockRing.requestReply(clock, role, asked, ticking()).then(answer => answer && answer.bytes);
const stamps = (reply: Uint8Array | null) => {
    assert.ok(reply);
    const view = new DataView(reply.buffer, reply.byteOffset, reply.byteLength);
    return { received: view.getBigInt64(80, true), sent: view.getBigInt64(88, true), epoch: view.getUint32(96, true), uncertainty: view.getUint32(100, true) };
};

test('nanoseconds is the exact round-half-even port of WorkshopNativeClock.FromMilliseconds', () => {
    assert.equal(clockRing.nanoseconds(0), 0n);
    assert.equal(clockRing.nanoseconds(1), 1_000_000n);
    assert.equal(clockRing.nanoseconds(123.456789), 123_456_789n);
    assert.equal(clockRing.nanoseconds(0.5e-6), 0n, 'exactly half a nanosecond rounds to even (0)');
    assert.equal(clockRing.nanoseconds(1.5e-6), 2n, 'exactly one and a half nanoseconds rounds to even (2)');
    for (const invalid of [-1, NaN, Infinity]) assert.throws(() => clockRing.nanoseconds(invalid), RangeError);
});

test('a valid probe is answered with itself followed by the two master stamps, their derivation epoch and how far it may be off', () => {
    const owner = peer(WorkshopRuntimeRole.Browser), asked = probe(owner);
    const reply = clockRing.encodeReply(asked, owner, 3_000_000n, 3_000_500n, 5, 315_800);
    assert.ok(reply);
    assert.equal(reply.length, ReplyBytes);
    assert.equal(ReplyBytes, 104);
    assertProbe(reply, WorkshopRuntimeRole.Browser, 7n);
    assert.deepEqual(stamps(reply), { received: 3_000_000n, sent: 3_000_500n, epoch: 5, uncertainty: 315_800 });
});

test('the master rejects every probe, stamp or epoch WorkshopClockWire.EncodeReply rejects', () => {
    const owner = peer(WorkshopRuntimeRole.Browser);
    const cases: Record<string, [Uint8Array, bigint, bigint, number, number?]> = {
        'another session': (() => { const p = probe(owner); p[8] ^= 1; return [p, 3_000_000n, 3_000_000n, 0]; })(),
        'another generation': (() => { const p = probe(owner); p[24] ^= 1; return [p, 3_000_000n, 3_000_000n, 0]; })(),
        'non-zero leading padding (the retired wire version 4)': (() => { const p = probe(owner); p[0] = 4; return [p, 3_000_000n, 3_000_000n, 0]; })(),
        'another requester role': [probe(peer(WorkshopRuntimeRole.Animation)), 3_000_000n, 3_000_000n, 0],
        'another origin': [probe(peer(WorkshopRuntimeRole.Browser, 5n)), 3_000_000n, 3_000_000n, 0],
        'a zero sequence': [probe(owner, 0n), 3_000_000n, 3_000_000n, 0],
        'a negative requester stamp': [probe(owner, 7n, -1n), 3_000_000n, 3_000_000n, 0],
        'a reply that reverses time': [probe(owner), 3_000_000n, 2_999_999n, 0],
        'a short probe': [probe(owner).subarray(0, 79), 3_000_000n, 3_000_000n, 0],
        'a negative epoch': [probe(owner), 3_000_000n, 3_000_000n, -1],
        'a fractional epoch': [probe(owner), 3_000_000n, 3_000_000n, 1.5],
        'a NaN epoch': [probe(owner), 3_000_000n, 3_000_000n, NaN],
        'a negative uncertainty': [probe(owner), 3_000_000n, 3_000_000n, 0, -1],
        'an uncertainty beyond 32 bits': [probe(owner), 3_000_000n, 3_000_000n, 0, 2 ** 32]
    };
    for (const [label, [asked, received, sent, epoch, uncertainty = 0]] of Object.entries(cases))
        assert.equal(clockRing.encodeReply(asked, owner, received, sent, epoch, uncertainty), null, label);
    assert.ok(clockRing.encodeReply(probe(owner), owner, 1_000_000n, 1_000_000n, 0, 0), 'control: an ordered answer is admitted');
});

test('a master whose clock reads a time before the session began answers all the same', async () => {
    // Each context's time origin carries the host clock's own setting, so a clock set back during a start reads like this.
    const before = -3_600_000_000_000n, clock = clockRing.attachClockRing(clockRing.createClockRing());
    const owner = peer(WorkshopRuntimeRole.Browser);
    const answer = ask(clock, WorkshopRuntimeRole.Browser, probe(owner));
    clockRing.serveRequests(clock, { [WorkshopRuntimeRole.Browser]: owner }, () => before);
    assert.equal(stamps(await answer).received, before);
    const exchange = clockRing.encodeDerivationExchange({ before: 1n, master: before, after: 2n, epoch: 0 });
    assert.equal(new DataView(exchange.buffer).getBigInt64(8, true), before);
});

function startMaster(buffer: SharedArrayBuffer, peers: Partial<Record<WorkshopRuntimeRole, Uint8Array>>) {
    const worker = new Worker(new URL('./clock-master-thread.js', import.meta.url), { workerData: { buffer, peers } });
    const failed = watch(worker);
    return Promise.race([new Promise<Worker>(resolve => worker.once('message', () => resolve(worker))), failed]);
}
// A worker that fails (its module import or its serving loop throws, or a message cannot be deserialized) fails the test that
// owns it: a start still waiting for the worker rejects at once, and stop() rethrows the failure after terminating the worker.
const failures = new WeakMap<Worker, unknown>();
function watch(worker: Worker) {
    worker.unref();
    const failed = new Promise<never>((_, reject) => {
        const fail = (error: unknown) => { if (!failures.has(worker)) failures.set(worker, error); reject(error); };
        worker.on('error', fail);
        worker.on('messageerror', fail);
    });
    failed.catch(() => {});
    return failed;
}
async function stop(worker: Worker) {
    await worker.terminate();
    if (failures.has(worker)) throw failures.get(worker);
}

test('a blocking master thread answers each requester through its own slot; a foreign probe is rejected explicitly', async () => {
    const buffer = clockRing.createClockRing(), clock = clockRing.attachClockRing(buffer);
    const browser = peer(WorkshopRuntimeRole.Browser), animation = peer(WorkshopRuntimeRole.Animation);
    const master = await startMaster(buffer, { [WorkshopRuntimeRole.Browser]: browser, [WorkshopRuntimeRole.Animation]: animation });
    try {
        const [a, b] = await Promise.all([
            ask(clock,WorkshopRuntimeRole.Browser, probe(browser, 1n)),
            ask(clock,WorkshopRuntimeRole.Animation, probe(animation, 1n))]);
        assert.ok(a); assert.ok(b);
        assertProbe(a, WorkshopRuntimeRole.Browser, 1n);
        assertProbe(b, WorkshopRuntimeRole.Animation, 1n);
        assert.ok(stamps(a).sent >= stamps(a).received, 'master stamps are ordered');
        assert.equal(stamps(a).epoch, 0, 'stamped under the initial derivation');
        await assert.rejects(ask(clock,WorkshopRuntimeRole.Browser, probe(animation, 2n)), /rejected/);
        assert.throws(() => ask(clock,WorkshopRuntimeRole.Browser, probe(browser, 3n)), /rejected/,
            'the rejection stays visible to the next probe');
        const exchange = clockRing.deriveExchange(clock, ticking(), 50);
        assert.ok(exchange);
        assert.ok(exchange.before === 1_500_000n && exchange.after > exchange.before && exchange.master > 1_500_000n && exchange.epoch === 0,
            'the derivation exchange returns the master reading, its bracket and its epoch');
    } finally { await stop(master); }
});

test('a drifted master is re-derived: the next exchange and every reply carry the new correction and epoch', async () => {
    const buffer = clockRing.createClockRing(), clock = clockRing.attachClockRing(buffer);
    const browser = peer(WorkshopRuntimeRole.Browser, 0n);
    const master = await startMaster(buffer, { [WorkshopRuntimeRole.Browser]: browser });
    try {
        // The stand-in master reads 1.5 ms plus 1 us per stamp: to a Simulation that asks at 0.5 ms it is 1 ms ahead.
        const drifted = clockRing.deriveExchange(clock, ticking(0.5), 50);
        assert.ok(drifted);
        assert.ok(drifted.master - drifted.before > 900_000n, 'the master reads ahead');
        const before = stamps(await ask(clock,WorkshopRuntimeRole.Browser, probe(browser, 1n)));
        assert.equal(clockRing.writeDerivation(clock, 500_000n - drifted.master, 23_612, true), 1);
        assert.deepEqual(clockRing.readDerivation(clock), { epoch: 1, correction: 500_000n - drifted.master, uncertainty: 23_612 });
        const corrected = clockRing.deriveExchange(clock, ticking(0.5), 50);
        assert.ok(corrected);
        assert.equal(corrected.epoch, 1);
        assert.ok(corrected.master >= 490_000n && corrected.master <= 510_000n, `the corrected reading ${corrected.master} matches the Simulation`);
        const after = stamps(await ask(clock,WorkshopRuntimeRole.Browser, probe(browser, 2n)));
        assert.equal(after.epoch, 1, 'requesters see the new epoch and recalibrate (WorkshopClockDerivationTests)');
        assert.equal(after.uncertainty, 23_612, 'and how far the new correction may be off');
        assert.ok(after.received < before.received, 'stamps moved by the correction');
        assert.throws(() => Reflect.apply(clockRing.writeDerivation, undefined, [clock, NaN, 0, false]), /Invalid integral nanosecond value/);
        assert.throws(() => clockRing.writeDerivation(clock, 0n, -1, false), /Invalid clock derivation uncertainty/);
        assert.throws(() => Reflect.apply(clockRing.writeDerivation, undefined, [clock, 0n, 0]), /must say whether it re-derives/);
        assert.throws(() => Reflect.apply(clockRing.writeDerivation, undefined, [clock, 0n, 0, 1]), /must say whether it re-derives/);
    } finally { await stop(master); }
});

test('a slew installs the new correction under the same epoch, so requester mappings keep their calibration', async () => {
    const buffer = clockRing.createClockRing(), clock = clockRing.attachClockRing(buffer);
    const browser = peer(WorkshopRuntimeRole.Browser, 0n);
    const master = await startMaster(buffer, { [WorkshopRuntimeRole.Browser]: browser });
    try {
        const before = stamps(await ask(clock,WorkshopRuntimeRole.Browser, probe(browser, 1n)));
        assert.equal(clockRing.writeDerivation(clock, -5_000n, 15_800, false), 0, 'a slew keeps the installed epoch');
        assert.deepEqual(clockRing.readDerivation(clock), { epoch: 0, correction: -5_000n, uncertainty: 15_800 });
        const after = stamps(await ask(clock,WorkshopRuntimeRole.Browser, probe(browser, 2n)));
        assert.equal(after.epoch, 0, 'replies after a slew carry the unchanged epoch');
        // The stand-in master advances 1 us per stamp; the slew pulls the next stamps 5 us back.
        assert.ok(after.received < before.received, 'stamps moved by the slewed correction');
        assert.equal(clockRing.writeDerivation(clock, 0n, 15_800, true), 1, 'a later re-derivation still advances the epoch');
    } finally { await stop(master); }
});

test('the Simulation heartbeat advances only when the Simulation beats, and a ring of another layout is refused', () => {
    const buffer = clockRing.createClockRing(), clock = clockRing.attachClockRing(buffer);
    assert.equal(clockRing.heartbeat(clock), 0);
    clockRing.beat(clock); clockRing.beat(clock);
    assert.equal(clockRing.heartbeat(clock), 2, 'the Browser reads exactly the beats of the Simulation event loop');
    assert.equal(clockRing.readDerivation(clock).epoch, 0, 'the heartbeat word is separate from the derivation epoch');
    // Story 9A.1 (F.10): the ring carries no layout version; a ring of another layout is refused by its structure.
    assert.equal('ClockRingVersion' in clockRing, false);
    assert.equal(new Int32Array(buffer)[1], 0, 'header word 1 is zero padding');
    assert.throws(() => clockRing.attachClockRing(new SharedArrayBuffer(clockRing.ClockRingBytes + 4)), /Unsupported clock ring layout/);
    assert.throws(() => clockRing.attachClockRing(new ArrayBuffer(clockRing.ClockRingBytes)), /Unsupported clock ring layout/);
});

test('a newer probe of the same requester supersedes an unconsumed answer, which resolves to null', async () => {
    const buffer = clockRing.createClockRing(), clock = clockRing.attachClockRing(buffer);
    const browser = peer(WorkshopRuntimeRole.Browser);
    const owners = { [WorkshopRuntimeRole.Browser]: browser };
    const first = ask(clock,WorkshopRuntimeRole.Browser, probe(browser, 1n));
    clockRing.serveRequests(clock, owners, () => 2_000_000n);            // answered, but not yet consumed by its requester
    const second = ask(clock,WorkshopRuntimeRole.Browser, probe(browser, 2n));
    clockRing.serveRequests(clock, owners, () => 3_000_000n);
    assert.equal(await first, null, 'the superseded exchange is discarded unread');
    const reply = await second;
    assert.equal(new DataView(reply!.buffer).getBigUint64(64, true), 2n);
});

test('a probe the master has not served is never overwritten: the next probe resolves null and the session continues', async () => {
    const clock = clockRing.attachClockRing(clockRing.createClockRing());
    const browser = peer(WorkshopRuntimeRole.Browser), owners = { [WorkshopRuntimeRole.Browser]: browser };
    const first = ask(clock,WorkshopRuntimeRole.Browser, probe(browser, 1n));
    assert.equal(await ask(clock,WorkshopRuntimeRole.Browser, probe(browser, 2n)), null, 'not sent, no throw');
    clockRing.serveRequests(clock, owners, () => 2_000_000n);            // the master finally serves the original request
    const reply = await first;
    assert.equal(new DataView(reply!.buffer).getBigUint64(64, true), 1n, 'the unserved probe was never torn or replaced');
    const next = ask(clock,WorkshopRuntimeRole.Browser, probe(browser, 3n));
    clockRing.serveRequests(clock, owners, () => 3_000_000n);
    assert.equal(new DataView((await next)!.buffer).getBigUint64(64, true), 3n, 'the slot is usable again');
});

// A requester whose role the master holds no peer for owns no session clock: its probe is rejected, while the role the master
// does hold a peer for is answered in the same scan (failure: a missing peer crashes the master, so no requester is answered).
test('a probe in a slot whose role has no expected peer is rejected and the other slot is still answered', async () => {
    const clock = clockRing.attachClockRing(clockRing.createClockRing());
    const browser = peer(WorkshopRuntimeRole.Browser), animation = peer(WorkshopRuntimeRole.Animation);
    const unexpected = ask(clock,WorkshopRuntimeRole.Animation, probe(animation, 1n));
    const expected = ask(clock,WorkshopRuntimeRole.Browser, probe(browser, 1n));
    clockRing.serveRequests(clock, { [WorkshopRuntimeRole.Browser]: browser }, () => 2_000_000n);
    await assert.rejects(unexpected, /rejected/, 'the Animation probe has no expected peer');
    const reply = await expected;
    assert.ok(reply, 'control: the Browser probe, whose peer the master holds, is answered');
    assertProbe(reply, WorkshopRuntimeRole.Browser, 1n);
});

// Defect: an asker that sleeps at once pays the device's whole wake time in every exchange, and a reply that waits for its turn of the
// event loop counts that wait as well, so that on a phone no exchange is short.
const cannotSleep = { value: () => assert.fail('slept although the answer came while it was watching') };
/** A clock during whose third reading `happens` takes place. */
const during = (happens: () => void) => { const now = ticking(); let reads = 0; return () => { if (++reads === 3) happens(); return now(); }; };
test('an answer that comes while the page still watches is taken at the moment it is seen', async () => {
    const clock = clockRing.attachClockRing(clockRing.createClockRing()), browser = peer(WorkshopRuntimeRole.Browser);
    const controlled = await controlledClock({ waitAsync: cannotSleep });
    const now = during(() => clockRing.serveRequests(clock, { [WorkshopRuntimeRole.Browser]: browser }, () => 2_000_000n));
    const asked = controlled.requestReply(clock, WorkshopRuntimeRole.Browser, probe(browser, 1n), now);
    for (let turn = 0; turn < 100; turn++) now(); // the page is busy before it takes the reply up
    const answer = await asked;
    assert.ok(answer);
    assertProbe(answer.bytes, WorkshopRuntimeRole.Browser, 1n);
    assert.ok(answer.received < 1.5 + clockRing.AnswerWatchMilliseconds, `taken at ${answer.received}`);
});
test('an answer that comes while the Simulation still watches does not wait for a wake', async () => {
    const clock = clockRing.attachClockRing(clockRing.createClockRing());
    const controlled = await controlledClock({ wait: cannotSleep });
    const exchange = controlled.deriveExchange(clock, during(() => clockRing.serveRequests(clock, {}, () => 1_501_000n)), 2);
    assert.ok(exchange);
    assert.equal(exchange.master, 1_501_000n);
});
test('the master sleeps only when no request follows the last one', async () => {
    const clock = clockRing.attachClockRing(clockRing.createClockRing()), browser = peer(WorkshopRuntimeRole.Browser);
    let sleeps = 0;
    const controlled = await controlledClock({ wait: { value: () => { sleeps++; return 'ok'; } } });
    const seen = clockRing.serveRequests(clock, {}, () => 1_501_000n);
    controlled.awaitRequest(clock, seen, ticking());
    assert.equal(sleeps, 1, 'control: nobody asks');
    const quick = ticking(1.5, 0.05);
    let reads = 0;
    controlled.awaitRequest(clock, seen, () => { if (++reads === 3) void ask(clock, WorkshopRuntimeRole.Browser, probe(browser, 1n)); return quick(); });
    assert.equal(sleeps, 1);
});

test('an unanswered derivation exchange returns null, a check while it is pending never blocks, and its late answer is consumed', async () => {
    const buffer = clockRing.createClockRing(), clock = clockRing.attachClockRing(buffer);
    let waits = 0;
    const controlled = await controlledClock({ wait: { value() { waits++; return 'timed-out'; } } });
    assert.equal(controlled.deriveExchange(clock, ticking(), 1), null, 'no master: the bounded wait times out');
    // Murdoch-2 M2: the slot still holds the unserved exchange, so the next check returns at once instead of
    // blocking the Simulation event loop for another timeout.
    assert.equal(controlled.deriveExchange(clock, ticking(), 500), null, 'a pending exchange is not re-posted');
    assert.equal(waits, 1, 'the pending check does not enter a second blocking wait');
    clockRing.serveRequests(clock, {}, () => 1_501_000n); // answer the original, timed-out request
    const continuing = await controlledClock({ wait: { value() {
        clockRing.serveRequests(clock, {}, () => 2_501_000n); // answer only the newly posted request
        return 'ok';
    } } });
    const exchange = continuing.deriveExchange(clock, ticking(), 50);
    assert.ok(exchange);
    assert.equal(exchange.master, 2_501_000n, 'the stale 1,501,000 reply was discarded, not returned for the new request');
    assert.equal(exchange.epoch, 0);
});

// Blind hunter 10 (Story 9.4b final round): a requester's wait for its reply is bounded by the mapping's probe lifetime,
// so a master that never answers releases the waiter (null: the mapping expires the probe) instead of leaking it.
test('a reply wait ends after the probe lifetime when the master never answers', async () => {
    const clock = clockRing.attachClockRing(clockRing.createClockRing());
    const browser = peer(WorkshopRuntimeRole.Browser);
    assert.equal(clockRing.ReplyWaitMilliseconds, 250);
    let timeout = 0;
    const controlled = await controlledClock({ waitAsync: { value(_words: unknown, _index: number, _expected: number, milliseconds: number) {
        timeout = milliseconds; return { async: true, value: Promise.resolve('timed-out') };
    } } });
    assert.equal(await controlled.requestReply(clock, WorkshopRuntimeRole.Browser, probe(browser, 1n), ticking()), null);
    assert.equal(timeout, 250);
    // The unserved request still owns the slot; once the master serves it the next probe proceeds.
    clockRing.serveRequests(clock, { [WorkshopRuntimeRole.Browser]: browser }, () => 2_000_000n);
    const next = ask(clock,WorkshopRuntimeRole.Browser, probe(browser, 2n));
    clockRing.serveRequests(clock, { [WorkshopRuntimeRole.Browser]: browser }, () => 3_000_000n);
    assert.equal(new DataView((await next)!.buffer).getBigUint64(64, true), 2n);
});

// One startup exchange that times out leaves the slot Requested. The startup loop must wait for that stale request, one real
// wait for each miss, and however long the master takes, the start completes.
test('startup qualification waits for a master that answers after a minute', async () => {
    const stalls = 30_000;
    const clock = clockRing.attachClockRing(clockRing.createClockRing());
    let stalledOutcomes = 0, qualified = 0, missed = 0;
    const controlled = await controlledClock({ wait: { value(_words: unknown, _index: number, _expected: number, timeout: number) {
        assert.ok(timeout > 0 && timeout <= 2, `waited ${timeout} ms`);
        if (stalledOutcomes < stalls) { stalledOutcomes++; return 'timed-out'; }
        clockRing.serveRequests(clock, {}, () => 1_501_000n);
        return 'ok';
    } } });
    await controlled.qualifyDerivation(clock, ticking(), 2, {
        qualified: () => qualified >= 3,
        qualify: exchange => { assert.equal(exchange.master, 1_501_000n); qualified++; },
        missed: () => { missed++; }, turn: async () => {}, retired: () => false
    });
    assert.equal(missed, stalls, 'one miss for each wait that timed out');
    assert.equal(qualified, 3, 'qualification eventually completes once the master serves requests');
});
// Defect: a master that sleeps while the event loop has its turn answers the next exchange late, so a turn after every slow or missing
// answer makes every exchange late, and the start waits for ever.
for (const [name, asleep] of [['slowly', 'wide'], ['too late', 'timed-out']] as const)
    test(`a master that answers ${name} after each turn of the event loop still qualifies the start`, async () => {
        const clock = clockRing.attachClockRing(clockRing.createClockRing());
        let awake = false, narrow = 0, turns = 0;
        const controlled = await controlledClock({ wait: { value() {
            if (!awake && asleep === 'timed-out') { awake = true; return 'timed-out'; }
            clockRing.serveRequests(clock, {}, () => 1_501_000n);
            return 'ok';
        } } });
        await controlled.qualifyDerivation(clock, ticking(), 2, {
            qualified: () => narrow === 16,
            qualify: () => { if (awake) narrow++; awake = true; },
            missed: () => {}, turn: async () => { awake = false; assert.ok(++turns < 100, 'the start makes no progress'); }, retired: () => false
        });
        assert.equal(narrow, 16);
    });
// Defect: a master that fails while it only ever answers slowly is never heard, because the loop leaves no turn for its message.
test('a master that always answers slowly leaves the event loop its turns', async () => {
    const clock = clockRing.attachClockRing(clockRing.createClockRing());
    const controlled = await controlledClock({ wait: { value() { clockRing.serveRequests(clock, {}, () => 1_501_000n); return 'ok'; } } });
    let turns = 0, slow = 0;
    await controlled.qualifyDerivation(clock, ticking(), 2, { qualified: () => false, qualify: () => { assert.ok(++slow < 1000); },
        missed: () => {}, turn: async () => { turns++; }, retired: () => turns === 10 });
    assert.equal(turns, 10);
});
// Defect: answers that all come in time but do not agree leave no turn, so the page hears nothing for as long as that lasts.
test('every batch of answers that do not agree leaves the event loop a turn', async () => {
    const clock = clockRing.attachClockRing(clockRing.createClockRing());
    const controlled = await controlledClock({ wait: { value() { clockRing.serveRequests(clock, {}, () => 1_501_000n); return 'ok'; } } });
    const batch = 64, disagreeing = 10;
    let answers = 0, turns = 0;
    await controlled.qualifyDerivation(clock, ticking(), 2, {
        qualified: () => answers === (disagreeing + 1) * batch,
        qualify: () => { answers++; },
        missed: () => assert.fail('every answer came in time'), turn: async () => { turns++; }, retired: () => false
    });
    assert.ok(turns >= disagreeing, `${turns} turns in ${disagreeing} batches`);
});
// Defect: a master that failed never answers, so a start without a time limit would wait for ever.
test('startup qualification ends when the session is retired while the master is silent', async () => {
    const clock = clockRing.attachClockRing(clockRing.createClockRing());
    const controlled = await controlledClock({ wait: { value: () => 'timed-out' } });
    let missed = 0;
    let turns = 0;
    await controlled.qualifyDerivation(clock, ticking(), 2, { qualified: () => false, qualify: () => assert.fail('no answer arrived'),
        missed: () => { missed++; }, turn: async () => { turns++; }, retired: () => turns === 3 });
    assert.ok(missed > 0);
});

test('signed nanosecond envelopes and ring corrections preserve adjacent large integers atomically', () => {
    const limit = (1n << 63n) - 1n;
    const exchange = clockRing.encodeDerivationExchange({ before: limit - 2n, master: limit - 1n, after: limit, epoch: 0xffffffff });
    const view = new DataView(exchange.buffer);
    assert.equal(view.getBigInt64(0, true), limit - 2n);
    assert.equal(view.getBigInt64(8, true), limit - 1n);
    assert.equal(view.getBigInt64(16, true), limit);
    assert.equal(view.getUint32(24, true), 0xffffffff);
    assert.equal(view.getUint32(28, true), 0);
    const correction = new Uint8Array(16), data = new DataView(correction.buffer);
    data.setBigInt64(0, -limit, true);
    data.setUint32(8, ClockDerivationOutcome.Rederived, true); data.setUint32(12, 1_015_800, true);
    assert.deepEqual(clockRing.decodeDerivationCorrection(correction), { correction: -limit, uncertainty: 1_015_800, outcome: ClockDerivationOutcome.Rederived });
    data.setUint32(8, 99, true);
    assert.throws(() => clockRing.decodeDerivationCorrection(correction));
    const clock = clockRing.attachClockRing(clockRing.createClockRing());
    clockRing.writeDerivation(clock, -limit, 0, false);
    for (const invalid of [limit + 1n, -limit - 2n]) {
        assert.throws(() => clockRing.writeDerivation(clock, invalid, 0, true), RangeError);
        assert.deepEqual(clockRing.readDerivation(clock), { epoch: 0, correction: -limit, uncertainty: 0 });
        assert.throws(() => clockRing.encodeDerivationExchange({ before: 0n, master: invalid, after: 1n, epoch: 0 }));
    }
    const owner = peer(WorkshopRuntimeRole.Browser, 0n);
    assert.equal(clockRing.encodeReply(probe(owner), owner, limit + 1n, limit + 1n, 0, 0), null);
    // A rejected external sample cannot publish a request; a valid retry still reaches the ordinary timeout.
    assert.throws(() => clockRing.deriveExchange(clock, () => NaN, 1));
    assert.equal(clockRing.deriveExchange(clock, ticking(), 1), null);
});
