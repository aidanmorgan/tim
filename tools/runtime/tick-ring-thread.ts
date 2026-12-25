// The writer's thread of the concurrent tick-ring test: it posts its ring, waits for the reader and then writes without a pause.
import assert from 'node:assert/strict';
import { parentPort, workerData } from 'node:worker_threads';
import { TickRingWriter } from '../../CuriousContraptions.web/wwwroot/tick-ring.js';
import { payload } from './tick-ring-fixture.js';
assert.ok(parentPort);
const port = parentPort, { records, depth, length } = workerData as { records: number; depth: number; length: number };
const writer = new TickRingWriter(depth), context = { world: 1, message: 0, depth };
writer.write(payload(1, length), context);
port.once('message', () => { for (let record = 2; record <= records; record++) writer.write(payload(record, length), context); });
writer.attach({ postMessage: message => port.postMessage(message) });
