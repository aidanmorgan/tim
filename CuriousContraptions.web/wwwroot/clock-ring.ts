// Schema const enums: their members are inlined, so this shipped module keeps no runtime import.
import { ClockDerivationOutcome, ClockSlotState, WorkshopRuntimeRole } from '../../tools/e2e/.wire/curious-contraptions/wire.js';
export type ClockRing = ReturnType<typeof attachClockRing>;
export interface ClockExchange { before: bigint; master: bigint; after: bigint; epoch: number; }
// Session clock ring: the typed ClockProbe/ClockReply query (WorkshopClockWire) between each requester and the
// Simulation-owned clock master context, through one SharedArrayBuffer with one request/reply slot per role.
// The master context never runs solver work, so a probe is stamped when it arrives, not when the Simulation's event
// loop next becomes free (Story 9.4b R5). The reply is the receipt: it carries the probe's own session, generation,
// role and sequence, plus the master derivation epoch its stamps were taken under and how far that derivation may be off.
// Each slot owns at most one outstanding exchange; a reply is consumed exactly once.
//
// Header (32 bytes): doorbell, zero padding, derivation seqlock word (odd while the Simulation writes), derivation
// epoch, Simulation heartbeat, derivation uncertainty in nanoseconds, and the signed i64 nanosecond correction the master
// adds to every stamp.
export const ClockRingBytes = 1024;
export const PeerBytes = 64, ProbeBytes = 80, ReplyBytes = 104;
// A requester waits for its reply at most WorkshopClockMapping.ProbeLifetime (250 ms): the mapping expires the probe
// then, so the wait is released instead of lingering after a failure or disposal (pinned by WorkerAbiTests).
export const ReplyWaitMilliseconds = 250;
// An asker watches the slot this long before it sleeps. To wake a sleeping context takes a phone from tens of microseconds to
// milliseconds, and that time is part of the measured exchange; an asker that is still awake sees the answer at once.
export const AnswerWatchMilliseconds = 1;
// The master watches for the next request this long after each answer, so exchanges in a row do not have to wake it.
export const RequestWatchMilliseconds = 0.25;
// Slots by WorkshopRuntimeRole: Browser and Animation request master time; the Simulation slot carries its derivation check.

// Int32 word indices; BigInt64 index 3 = bytes 24..31.
const Doorbell = 0, DerivationSequence = 2, DerivationEpoch = 3, Heartbeat = 4, DerivationUncertainty = 5, CorrectionBits = 3;
const HeaderBytes = 32, SlotBytes = 256, ProbeOffset = 8, ReplyOffset = 96;
const SlotOrder: Partial<Record<WorkshopRuntimeRole, number>> = Object.freeze({ [WorkshopRuntimeRole.Browser]: 0, [WorkshopRuntimeRole.Animation]: 1, [WorkshopRuntimeRole.Simulation]: 2 });

function slotBase(role: WorkshopRuntimeRole) {
    const index = SlotOrder[role];
    if (index === undefined) throw new Error('Unknown clock ring role.');
    return HeaderBytes + index * SlotBytes;
}

export function createClockRing() {
    if (typeof SharedArrayBuffer === 'undefined') throw new Error('The clock ring requires cross-origin isolation.');
    return new SharedArrayBuffer(ClockRingBytes);
}

export function attachClockRing(buffer: unknown) {
    if (!(buffer instanceof SharedArrayBuffer) || buffer.byteLength !== ClockRingBytes)
        throw new Error('Unsupported clock ring layout.');
    const words = new Int32Array(buffer), bytes = new Uint8Array(buffer);
    return { buffer, words, bytes, wide: new BigInt64Array(buffer), view: new DataView(buffer) };
}

function stateIndex(role: WorkshopRuntimeRole) { return slotBase(role) / 4; }

function ring(bell: ClockRing) {
    Atomics.add(bell.words, Doorbell, 1);
    Atomics.notify(bell.words, Doorbell);
}

/** Whether the word stopped holding `value` within `milliseconds`, watched without sleeping. */
function watch(clock: ClockRing, index: number, value: number, now: () => number, milliseconds: number) {
    const end = now() + milliseconds;
    while (Atomics.load(clock.words, index) === value) if (now() >= end) return false;
    return true;
}

function sameProbe(clock: ClockRing, base: number, probe: Uint8Array) {
    for (let i = 0; i < ProbeBytes; i++) if (clock.bytes[base + ProbeOffset + i] !== probe[i]) return false;
    return true;
}

const MinimumStamp = -(1n << 63n), MaximumStamp = (1n << 63n) - 1n;
function signedNanoseconds(value: bigint) {
    if (typeof value !== 'bigint' || value < MinimumStamp || value > MaximumStamp)
        throw new RangeError('Invalid integral nanosecond value.');
    return value;
}
const isWord = (value: number) => Number.isInteger(value) && value >= 0 && value <= 0xffffffff;
export function encodeDerivationExchange(exchange: ClockExchange) {
    const { before, master, after, epoch } = exchange;
    signedNanoseconds(before); signedNanoseconds(master); signedNanoseconds(after);
    if (before < 0n || master < 0n || after < before || !isWord(epoch))
        throw new RangeError('Invalid clock derivation exchange.');
    const bytes = new Uint8Array(32), view = new DataView(bytes.buffer);
    view.setBigInt64(0, before, true); view.setBigInt64(8, master, true); view.setBigInt64(16, after, true);
    view.setUint32(24, epoch, true);
    return bytes;
}
export function decodeDerivationCorrection(bytes: Uint8Array) {
    if (bytes.length !== 16) throw new RangeError('Unsupported clock correction envelope.');
    const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
    const outcome = view.getUint32(8, true);
    if (outcome !== ClockDerivationOutcome.Consistent && outcome !== ClockDerivationOutcome.Slewed && outcome !== ClockDerivationOutcome.Rederived)
        throw new RangeError('Invalid clock correction outcome.');
    return { correction: view.getBigInt64(0, true), uncertainty: view.getUint32(12, true), outcome };
}

/** Master: the current derivation, read under the seqlock so a correction and its epoch are never torn apart. */
export function readDerivation(clock: ClockRing) {
    for (;;) {
        const begin = Atomics.load(clock.words, DerivationSequence);
        if ((begin & 1) !== 0) continue;
        const epoch = Atomics.load(clock.words, DerivationEpoch);
        const correction = Atomics.load(clock.wide, CorrectionBits);
        const uncertainty = Atomics.load(clock.words, DerivationUncertainty) >>> 0;
        if (Atomics.load(clock.words, DerivationSequence) === begin) return { epoch, correction, uncertainty };
    }
}

/**
 * Simulation (the single writer): installs a derivation correction and its uncertainty in nanoseconds, and returns the epoch
 * it is stamped under. A slew
 * keeps the epoch (requester mappings absorb it within their drift budget); a re-derivation advances it, so every
 * requester recalibrates on its next reply.
 */
export function writeDerivation(clock: ClockRing, correction: bigint, uncertainty: number, rederive: boolean) {
    signedNanoseconds(correction);
    if (!isWord(uncertainty)) throw new RangeError('Invalid clock derivation uncertainty.');
    if (typeof rederive !== 'boolean') throw new Error('A clock derivation write must say whether it re-derives.');
    const begin = Atomics.load(clock.words, DerivationSequence);
    if ((begin & 1) !== 0) throw new Error('A clock derivation write is already in progress.');
    const epoch = Atomics.load(clock.words, DerivationEpoch);
    if (begin >= 0x7ffffffd || (rederive && epoch >= 0x7fffffff)) throw new Error('Clock derivation sequence exhausted.');
    Atomics.store(clock.words, DerivationSequence, begin + 1);
    Atomics.store(clock.wide, CorrectionBits, correction);
    Atomics.store(clock.words, DerivationUncertainty, uncertainty);
    if (rederive) Atomics.store(clock.words, DerivationEpoch, epoch + 1);
    Atomics.store(clock.words, DerivationSequence, begin + 2);
    return rederive ? epoch + 1 : epoch;
}

/** Simulation: a sign that it works, before every tick and at every check of the clock. */
export function beat(clock: ClockRing) { Atomics.add(clock.words, Heartbeat, 1); }

/** Browser: the number of those signs. While it stands still, one step of work is taking long; that never ends a session. */
export function heartbeat(clock: ClockRing) { return Atomics.load(clock.words, Heartbeat); }

/** A reply and the requester's native milliseconds at which it saw the answer; what the requester does before it takes the reply up is no
 * part of the exchange. */
export interface ClockAnswer { bytes: Uint8Array; received: number; }
/**
 * Requester: posts one probe and resolves with its answer, consuming the slot, or with null when the probe was not
 * answered as sent. Null covers two cases. A newer probe of the same requester superseded it (its mapping expired the
 * old probe; the stale answer is discarded unread). Or the master has not yet served the previous probe, so this one
 * is not written at all: an unserved request is never overwritten (the master may be reading it), and the requester's
 * mapping times the unsent probe out, then recovers or recalibrates as counted telemetry (game-grade envelope). A
 * rejected probe does not own this session clock: that is a protocol violation, never a lapse, and fails explicitly.
 */
export function requestReply(clock: ClockRing, role: WorkshopRuntimeRole, probe: Uint8Array, now: () => number): Promise<ClockAnswer | null> {
    if (role === WorkshopRuntimeRole.Simulation) throw new Error('The Simulation slot carries no probe.');
    if (!(probe instanceof Uint8Array) || probe.length !== ProbeBytes) throw new Error('Invalid clock probe width.');
    const state = stateIndex(role), base = slotBase(role);
    const previous = Atomics.load(clock.words, state);
    if (previous === ClockSlotState.Rejected) throw new Error('Clock master rejected a probe that does not own this session clock.');
    if (previous === ClockSlotState.Requested) return Promise.resolve(null);
    clock.bytes.set(probe, base + ProbeOffset);
    Atomics.store(clock.words, state, ClockSlotState.Requested);
    ring(clock);
    const owned = probe.slice();
    const settle = () => {
        const received = now();
        if (!sameProbe(clock, base, owned)) return null;
        const outcome = Atomics.load(clock.words, state);
        if (outcome === ClockSlotState.Replied) {
            const bytes = clock.bytes.slice(base + ReplyOffset, base + ReplyOffset + ReplyBytes);
            Atomics.store(clock.words, state, ClockSlotState.Idle);
            return { bytes, received };
        }
        throw new Error(outcome === ClockSlotState.Rejected ? 'Clock master rejected a probe that does not own this session clock.'
            : 'Clock slot left its owned exchange.');
    };
    const answer = async () => {
        if (!watch(clock, state, ClockSlotState.Requested, now, AnswerWatchMilliseconds)) {
            const wait = Atomics.waitAsync(clock.words, state, ClockSlotState.Requested, ReplyWaitMilliseconds);
            if (wait.async && await wait.value === 'timed-out' && Atomics.load(clock.words, state) === ClockSlotState.Requested) return null;
        }
        return settle();
    };
    return answer();
}

/** Exact port of WorkshopNativeClock.FromMilliseconds: round-half-even integer nanoseconds of an IEEE double. */
export function nanoseconds(milliseconds: number) {
    if (!Number.isFinite(milliseconds) || milliseconds < 0) throw new RangeError('Invalid native milliseconds.');
    const view = new DataView(new ArrayBuffer(8));
    view.setFloat64(0, milliseconds, true);
    const bits = view.getBigUint64(0, true);
    const exponent = Number((bits >> 52n) & 0x7ffn);
    let significand = bits & 0xfffffffffffffn;
    if (exponent !== 0) significand |= 1n << 52n;
    if (significand === 0n) return 0n;
    const power = exponent === 0 ? -1074 : exponent - 1023 - 52;
    if (power >= 0) throw new RangeError('Native milliseconds exceed the nanosecond range.');
    const shift = BigInt(-power);
    if (shift >= 128n) return 0n;
    const numerator = significand * 1000000n, denominator = 1n << shift;
    let quotient = numerator >> shift;
    const twice = (numerator & (denominator - 1n)) * 2n;
    if (twice > denominator || (twice === denominator && (quotient & 1n) !== 0n)) quotient++;
    if (quotient > 0x7fffffffffffffffn) throw new RangeError('Native milliseconds exceed the nanosecond range.');
    return quotient;
}

/** Master: the checks of WorkshopClockWire.DecodeProbe against the expected peer of that slot's role. */
export function probeOwnsPeer(probe: Uint8Array, peer: Uint8Array) {
    if (probe.length !== ProbeBytes || peer.length !== PeerBytes) return false;
    for (let i = 0; i < PeerBytes; i++) if (probe[i] !== peer[i]) return false;
    const view = new DataView(probe.buffer, probe.byteOffset, probe.byteLength);
    return view.getBigUint64(64, true) !== 0n && view.getBigInt64(72, true) >= 0n;
}

/** Master: WorkshopClockWire.EncodeReply. The probe is copied unchanged, then the two master stamps, their epoch and uncertainty. */
export function encodeReply(probe: Uint8Array, peer: Uint8Array, received: bigint, sent: bigint, epoch: number, uncertainty: number) {
    const origin = new DataView(peer.buffer, peer.byteOffset, peer.byteLength).getBigInt64(32, true);
    if (typeof received !== 'bigint' || typeof sent !== 'bigint' || received > MaximumStamp || sent > MaximumStamp ||
        !probeOwnsPeer(probe, peer) || received < origin || sent < received || !isWord(epoch) || !isWord(uncertainty))
        return null;
    const reply = new Uint8Array(ReplyBytes);
    reply.set(probe, 0);
    const view = new DataView(reply.buffer);
    view.setBigInt64(80, received, true);
    view.setBigInt64(88, sent, true);
    view.setUint32(96, epoch, true);
    view.setUint32(100, uncertainty, true);
    return reply;
}

/**
 * Master: serves every requested slot once. `derivedNow` returns the master-domain reading before correction, in
 * integral nanoseconds; each served slot is stamped under one read of the derivation. `peers` maps each requester
 * role to its expected peer bytes; a probe in a slot whose role has no expected peer owns no session clock, so it is
 * rejected. Returns the doorbell value the scan started from.
 */
export function serveRequests(clock: ClockRing, peers: Readonly<Partial<Record<WorkshopRuntimeRole, Uint8Array>>>, derivedNow: () => bigint) {
    const seen = Atomics.load(clock.words, Doorbell);
    for (const role of [WorkshopRuntimeRole.Browser, WorkshopRuntimeRole.Animation, WorkshopRuntimeRole.Simulation]) {
        const state = stateIndex(role), base = slotBase(role);
        if (Atomics.load(clock.words, state) !== ClockSlotState.Requested) continue;
        const { epoch, correction, uncertainty } = readDerivation(clock);
        const masterNow = () => {
            const value = signedNanoseconds(signedNanoseconds(derivedNow()) + correction);
            if (value < 0n) throw new Error('Clock master reading precedes the Simulation origin.');
            return value;
        };
        if (role === WorkshopRuntimeRole.Simulation) {
            clock.view.setBigInt64(base + ReplyOffset, masterNow(), true);
            clock.view.setBigUint64(base + ReplyOffset + 8, BigInt(epoch), true);
            Atomics.store(clock.words, state, ClockSlotState.Replied);
        } else {
            const received = masterNow();
            const probe = clock.bytes.slice(base + ProbeOffset, base + ProbeOffset + ProbeBytes);
            const peer = peers[role];
            const reply = peer ? encodeReply(probe, peer, received, masterNow(), epoch, uncertainty) : null;
            if (reply) clock.bytes.set(reply, base + ReplyOffset);
            Atomics.store(clock.words, state, reply ? ClockSlotState.Replied : ClockSlotState.Rejected);
        }
        Atomics.notify(clock.words, state);
    }
    return seen;
}

/** Master: watches for a request after `seen`, then blocks until a requester rings. Only a dedicated clock context may block. */
export function awaitRequest(clock: ClockRing, seen: number, now: () => number) {
    if (!watch(clock, Doorbell, seen, now, RequestWatchMilliseconds)) Atomics.wait(clock.words, Doorbell, seen);
}

// Slow or missing answers in a row before a turn of the event loop. A master that has slept answers its first request late, so an
// exchange that follows a turn is often slow and those that follow at once are not.
const ExchangesBetweenTurns = 4;
/**
 * Simulation startup: runs derivation exchanges until `host.qualified()` (WorkshopClockDerivation.Qualify through the
 * host). Every missed attempt costs a full timeout of real waiting: an exchange that timed out leaves its request in the
 * slot, and the next attempt waits for the master to serve that stale request (or times out again) instead of counting
 * a miss at once. A master that answers late or slowly has no limit. After every few such answers in a row
 * `host.turn()` gives the event loop a turn, so a master that failed is heard and `host.retired()` ends the loop.
 * `host.qualify` returns whether the exchange was evidence.
 */
export async function qualifyDerivation(clock: ClockRing, now: () => number, timeoutMilliseconds: number, host: { qualified(): boolean; qualify(exchange: ClockExchange): boolean; missed(): void; turn(): Promise<void>; retired(): boolean }) {
    const state = stateIndex(WorkshopRuntimeRole.Simulation);
    let slow = 0;
    while (!host.retired() && !host.qualified()) {
        let exchange: ClockExchange | null = null;
        if (Atomics.load(clock.words, state) === ClockSlotState.Requested) {
            // Served late: the next exchange consumes that answer unread and posts its own.
            if (Atomics.wait(clock.words, state, ClockSlotState.Requested, timeoutMilliseconds) !== 'timed-out') continue;
        } else exchange = deriveExchange(clock, now, timeoutMilliseconds);
        if (exchange === null) host.missed();
        slow = exchange !== null && host.qualify(exchange) ? 0 : slow + 1;
        if (slow === ExchangesBetweenTurns) { slow = 0; await host.turn(); }
    }
}

/**
 * Simulation: one synchronous derivation exchange, bounded by `timeoutMilliseconds`. Returns the master reading, the
 * Simulation's own [before, after] bracket in integral nanoseconds and the derivation epoch the master stamped under,
 * or null when the master did not answer in time (its slot is then left to the master, never rewritten). An earlier
 * exchange still unanswered makes this one return null at once, so a check blocks the Simulation's event loop for at
 * most one timeout.
 */
export function deriveExchange(clock: ClockRing, now: () => number, timeoutMilliseconds: number) {
    const state = stateIndex(WorkshopRuntimeRole.Simulation), base = slotBase(WorkshopRuntimeRole.Simulation);
    if (Atomics.load(clock.words, state) === ClockSlotState.Requested) return null;
    // A late answer to an exchange that timed out is consumed unread before a new exchange is posted.
    if (Atomics.load(clock.words, state) === ClockSlotState.Replied) Atomics.store(clock.words, state, ClockSlotState.Idle);
    if (Atomics.load(clock.words, state) !== ClockSlotState.Idle) throw new Error('Clock derivation slot left its owned exchange.');
    const started = now(), before = nanoseconds(started);
    Atomics.store(clock.words, state, ClockSlotState.Requested);
    ring(clock);
    if (!watch(clock, state, ClockSlotState.Requested, now, Math.min(AnswerWatchMilliseconds, timeoutMilliseconds)) &&
        Atomics.wait(clock.words, state, ClockSlotState.Requested, Math.max(0, timeoutMilliseconds - (now() - started))) === 'timed-out') return null;
    const after = nanoseconds(now());
    if (Atomics.load(clock.words, state) !== ClockSlotState.Replied) throw new Error('Clock derivation slot left its owned exchange.');
    const master = clock.view.getBigInt64(base + ReplyOffset, true);
    const epoch = Number(clock.view.getBigUint64(base + ReplyOffset + 8, true));
    Atomics.store(clock.words, state, ClockSlotState.Idle);
    return { before, master, after, epoch };
}
