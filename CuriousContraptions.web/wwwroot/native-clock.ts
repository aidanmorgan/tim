// A schema const enum: its members are inlined, so this shipped module keeps no runtime import.
import { NativeClockProfile } from '../../tools/e2e/.wire/curious-contraptions/wire.js';
// External native boundary. Qualification is the live precision witness under cross-origin
// isolation: no browser identity pin. UA-CH identity, where available, is logged as evidence only.
// Conservative error 84.1255us; declaration stays 100us. A small increment alone never qualifies.
enum Phase { fresh, admitting, ready, retired }
// A verdict takes at most 4096 readings, well under a millisecond on a free device. On a busy one a check stops after a millisecond and
// the next goes on, so that checking never holds the game up.
const VERDICT_READS = 4096, CHECK_MILLISECONDS = 1, CHECK_INTERVAL_MILLISECONDS = 250;
// A fine step is at most 7 microseconds. A margin of 0.5 microseconds stays clear of rounding in a reading.
const FINE_STEP = 0.007, ROUNDING = 0.0005;
let phase: Phase = Phase.fresh, last = 0, qualifiedAt = 0, checkedAt = 0, witnessDelta = 0, renewals = 0, pairs = 0, lastDelta = NaN;
function reject(message: string): never {
    phase = Phase.retired;
    throw new Error('Unsupported native clock: ' + message);
}
function read() {
    if (phase === Phase.retired) throw new Error('Native clock generation is retired.');
    if (!globalThis.isSecureContext || !globalThis.crossOriginIsolated) reject('secure isolation is required.');
    const value = performance.now();
    if (!Number.isFinite(value) || value < 0 || value < last) reject('invalid or reversed reading.');
    last = value;
    return value;
}
/**
 * True when readings show the clock's fine step; false when this check was too short to tell. Every reading is a whole number of steps, so
 * two gaps between readings that differ by a fine step show it as well as one fine gap does, however slowly a busy device reads.
 * A clock that shows no fine step in all the readings of a verdict is too coarse.
 */
function qualify(start: number): boolean {
    let previous = start;
    while (pairs < VERDICT_READS && previous - start < CHECK_MILLISECONDS) {
        const current = read();
        const delta = current - previous;
        const step = delta <= FINE_STEP ? delta : Math.abs(delta - lastDelta);
        lastDelta = delta;
        if (step > ROUNDING && step <= FINE_STEP) {
            qualifiedAt = checkedAt = current;
            witnessDelta = step;
            renewals++;
            pairs = 0;
            return true;
        }
        pairs++;
        previous = current;
    }
    checkedAt = last;
    if (pairs >= VERDICT_READS) reject('its steps are too coarse.');
    return false;
}
async function describeSource() {
    // Evidence only; a browser without UA-CH (Safari, Firefox) or one that refuses the lookup proceeds straight to the witness.
    try {
        const source = navigator as Navigator & { userAgentData?: { getHighEntropyValues(keys: string[]): Promise<{ fullVersionList?: { brand: string; version: string }[]; platform?: string }> } };
        if (!source.userAgentData?.getHighEntropyValues) return 'identity unavailable';
        const identity = await source.userAgentData.getHighEntropyValues(['fullVersionList', 'platform']);
        const brands = (identity.fullVersionList ?? []).map(value => value.brand + ' ' + value.version).join(', ');
        return (identity.platform ?? 'unknown platform') + ': ' + (brands || 'no brands');
    } catch { return 'identity unavailable'; }
}
export async function admitNativeClock() {
    if (phase !== Phase.fresh) throw new Error('Native clock admission is not repeatable.');
    phase = Phase.admitting; // Reserve this generation before the asynchronous evidence lookup.
    try {
        console.info('Native clock source: ' + await describeSource());
        // A busy device is given a turn and tried again, without limit: slowness is not a fault.
        while (!qualify(read())) await new Promise(resolve => setTimeout(resolve));
        phase = Phase.ready;
    } catch (error) { phase = Phase.retired; throw error; }
}
export function nativeNow() {
    if (phase !== Phase.ready) throw new Error('Native clock has not qualified.');
    const current = read();
    if (current - checkedAt <= CHECK_INTERVAL_MILLISECONDS) return current;
    qualify(current); // too busy to tell: the earlier qualification stands, and the next check goes on
    return last;
}
export function nativeClockEvidence() {
    return [NativeClockProfile.IsolatedWitnessedPerformanceNow, globalThis.isSecureContext ? 1 : 0, globalThis.crossOriginIsolated ? 1 : 0,
        qualifiedAt, witnessDelta, renewals, last];
}
