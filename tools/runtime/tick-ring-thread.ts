// The writer's thread of the concurrent tick-ring test: it posts its ring, waits for the reader and then writes without a pause.
import assert from 'node:assert/strict';
import { parentPort, workerData } from 'node:worker_threads';
import { TickRingWriter } from '../../CuriousContraptions.web/wwwroot/tick-ring.js';
import { payload } from './tick-ring-fixture.js';

assert.ok(parentPort);
const given: unknown = workerData;
assert.ok(typeof given === 'object' && given !== null && 'records' in given && 'depth' in given && 'length' in given);
const port = parentPort, { records, depth, length } = given;
assert.ok(typeof records === 'number' && typeof depth === 'number' && typeof length === 'number');
const writer = new TickRingWriter(depth);
const write = (record: number): void => writer.write(payload(record, length), { world: 1, tick: record, message: 0, depth });
write(1);
port.once('message', () => { for (let record = 2; record <= records; record++) write(record); });
writer.attach({ postMessage: message => port.postMessage(message) });
