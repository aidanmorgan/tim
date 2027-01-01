// Executes the shipped Animation transport with a managed export boundary, never a game solver.
import assert from 'node:assert/strict';
import test from 'node:test';
import { animationWorker } from './animation-worker-harness.js';

// The managed worker writes each of its answers into the same memory. A batch that is dropped or replaced here is a moment the page cannot draw.
test('every batch and every answer reaches the page once, in order and as it was when it was sent, and none after disposal', async () => {
    const worker = await animationWorker();
    const posted = (): string[] => worker.messages.flatMap(message => {
        if (message.animationBatch) return [`batch ${message.animationBatch[0]}`];
        return message.animationOutput ? [`answer ${message.animationOutput[0]}`] : [];
    });
    const reused = new Uint8Array(1);
    const send = (kind: 'batch' | 'reply', value: number): void => { reused[0] = value; worker.imports[kind](reused); };
    send('batch', 1); send('batch', 2); send('reply', 3); send('batch', 4);
    assert.deepEqual(posted(), ['batch 1', 'batch 2', 'answer 3', 'batch 4']);
    worker.receive({ dispose: true });
    send('batch', 5); send('reply', 6);
    assert.equal(posted().length, 4);
    assert.equal(worker.closed, 1);
    assert.equal(worker.failures(), 0);
});
