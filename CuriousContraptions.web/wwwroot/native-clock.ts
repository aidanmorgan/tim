// A schema const enum: its members are inlined, so this shipped module keeps no runtime import.
import { NativeClockProfile } from '../../tools/e2e/.wire/curious-contraptions/wire.js';
// External native boundary. Qualification is the live precision witness under cross-origin
// isolation: no browser identity pin. UA-CH identity, where available, is logged as evidence only.
// Conservative error 84.1255us; declaration stays 100us. A small increment alone never qualifies.
enum Phase { fresh, admitting, ready, retired }
let phase: Phase = Phase.fresh, last = 0, qualifiedAt = 0, triedAt = 0, witnessDelta = 0, renewals = 0;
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
/** True when an adjacent pair of readings shows the clock's fine step; false when a busy device read too slowly to tell. */
function qualify(start: number): boolean {
    let previous = start, repeated = false;
    triedAt = start;
    // Including the caller's anchor, at most 4096 native reads. Scheduling gaps do not
    // prove coarse precision; only a fresh adjacent pair can qualify after any gap.
    for (let i = 1; i < 4096; i++) {
        const current = read();
        const delta = current - previous;
        if (delta > 0 && delta <= 0.007) {
            qualifiedAt = current;
            witnessDelta = delta;
            renewals++;
            return true;
        }
        repeated ||= delta === 0;
        previous = current;
    }
    // A repeated reading shows that reading is faster than the clock's step, so a fine step would have been seen.
    if (repeated) reject('its steps are too coarse.');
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
    if (current - triedAt <= 250) return current;
    qualify(current); // too busy to tell: the earlier qualification stands until the next try
    return last;
}
export function nativeClockEvidence() {
    return [NativeClockProfile.IsolatedWitnessedPerformanceNow, globalThis.isSecureContext ? 1 : 0, globalThis.crossOriginIsolated ? 1 : 0,
        qualifiedAt, witnessDelta, renewals, last];
}
