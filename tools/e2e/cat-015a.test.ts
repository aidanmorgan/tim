// CAT-015a preloaded-contact preparation. Recharge/Battery and campaign admission remain separate prerequisites.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { lastOf } from './last-of.ts';
import { ToolKind, WorkshopDriver } from './workshop-driver.ts';
import { decodeWorkshopResponse, energyStore, authoredState, decodeSavedConstruction, parameter, contactHits, storedEnergy } from './workshop-wire.ts';
import type { BodyRead, WorkshopResponse, InstanceRecord } from './.wire/curious-contraptions/wire.ts';

interface Vector { x: number; y: number; z: number }
interface BodyState { id: bigint; cell: Vector; local: Vector; rotation: Vector & { w: number }; velocity: Vector; angularVelocity: Vector }

function bodyState(b: BodyRead): BodyState {
    return {
        id: b.id(),
        cell: { x: b.cell()!.x(), y: b.cell()!.y(), z: b.cell()!.z() },
        local: { x: b.local()!.x(), y: b.local()!.y(), z: b.local()!.z() },
        rotation: { x: b.rotation()!.x(), y: b.rotation()!.y(), z: b.rotation()!.z(), w: b.rotation()!.w() },
        velocity: { x: b.velocity()!.x(), y: b.velocity()!.y(), z: b.velocity()!.z() },
        angularVelocity: { x: b.angularVelocity()!.x(), y: b.angularVelocity()!.y(), z: b.angularVelocity()!.z() },
    };
}
async function scenario(kind: ToolKind.Basketball | ToolKind.Bowling,duration: number): Promise<void> {
    const driver = await WorkshopDriver.launch();
    const errors: string[] = [];
    const observations: WorkshopResponse[] = [];
    driver.page.on('console', message => {
        const text = message.text();
        if (/CCGPU_TRANSPORT_FAILURE|CCGPU_STARTUP_EXCEPTION|Unhandled exception|Impulse occurrence dropped/u.test(text)) errors.push(text);
        if (text.startsWith('CCGPU ')) observations.push(decodeWorkshopResponse(Buffer.from(text.slice(6), 'base64')));
    });
    driver.page.on('pageerror', error => errors.push(error.message));
    try {
        await driver.selectTool(kind);
        await driver.placeOnCanvas(720, 485);
        await driver.stackUnderLiftedBall(ToolKind.Bumper, 150);
        const authored = bodyState(lastOf(observations).bodies(0)!);
        const { slot: construction } = await driver.save();
        const fbSave = decodeSavedConstruction(construction);
        const c = fbSave.construction()!;
        const payloadPartId = kind === ToolKind.Basketball ? 'ball' : 'bowling';
        let ballInst: InstanceRecord | null = null;
        let bumperInst: InstanceRecord | null = null;
        for (let i = 0; i < c.instancesLength(); i++) {
            const inst = c.instances(i)!;
            if (inst.partId() === payloadPartId) ballInst = inst;
            if (inst.partId() === 'bumper') bumperInst = inst;
        }
        assert.ok(ballInst && bumperInst, 'Construction contains payload and bumper instances');
        assert.equal(parameter(bumperInst, 'strength'), 8, 'Placed bumper strength is 8m/s');
        assert.equal(ballInst.cell()!.x(), bumperInst.cell()!.x(), 'Payload and bumper share the complete f32 X contact cell');
        assert.equal(ballInst.cell()!.z(), bumperInst.cell()!.z(), 'Payload and bumper share the complete f32 Z contact cell');
        assert.equal(ballInst.local()!.x(), bumperInst.local()!.x(), 'Payload and bumper share the complete f32 X contact local');
        assert.equal(ballInst.local()!.z(), bumperInst.local()!.z(), 'Payload and bumper share the complete f32 Z contact local');
        assert.equal(bumperInst.cell()!.y(), 48, 'Bumper is on the 3m placement plane');
        assert.ok(ballInst.cell()!.y() > 80, 'Payload is visibly lifted above the bumper');
        await driver.reload();
        await driver.load();
        assert.deepEqual(authoredState((await driver.save()).slot), authoredState(construction), 'Save/Load preserves every authored bumper and payload field');
        const loaded = lastOf(observations);
        assert.equal(loaded.bodiesLength(), 1, 'Loaded construction has one dynamic payload');
        const built = bodyState(loaded.bodies(0)!);
        assert.deepEqual(built, authored, 'Save/Load restores the exact placed payload');
        await driver.run();
        const samples: { y: number; vy: number }[] = [];
        const started = Date.now();
        while (Date.now() - started < duration) {
            const pose = await driver.readLatestPose();
            if (pose?.bodies[0]) samples.push({ y: pose.bodies[0].py, vy: pose.bodies[0].vy });
            await driver.page.waitForTimeout(20);
        }
        await driver.pauseSimulation();
        const paid = lastOf(observations);
        // Story 9A.23 D9: the last hit's debit from the owner's stores (the occurrence rows are device-private).
        const hits = contactHits(observations);
        assert.ok(paid.contactWorksLength() >= 1 && hits.length > 0);
        const remaining = storedEnergy(energyStore(paid, paid.contactWorks(0)!.store()));
        const debit = lastOf(hits).debit;
        const effect = debit > 0 ? 1 : 0;
        const count = paid.contactWorks(0)!.occurrenceCount();
        const history = await driver.readAnimationSamplesForTarget(String((2n << 32n) + 2n));
        assert.ok(history.some(value => value.value > .5), 'A paid impact must produce its gold-ring pulse');
        assert.equal(history.at(-1)?.value, 0, 'Paid pulse must return to neutral');
        const maximumUpwardSpeed = Math.max(...samples.map(value => value.vy));
        console.log(JSON.stringify({ kind, remaining, debit, effect, count, maximumUpwardSpeed, samples }));
        if (kind === ToolKind.Basketball) {
            assert.ok(maximumUpwardSpeed > 7.2 && maximumUpwardSpeed <= 8.01, String(maximumUpwardSpeed));
            assert.ok(remaining > 0 && remaining < 32);
            assert.ok(debit > 0 && effect === 1 && count === 1);
            assert.ok(Math.abs(remaining + debit - 32) < 1e-5);
        } else {
            assert.ok(maximumUpwardSpeed > 3.5 && maximumUpwardSpeed < 6, '4kg payload must get only the affordable partial boost');
            assert.equal(remaining, 0, 'Partial first payout exhausts the finite store');
            assert.ok(count >= 2, 'The ball must return to the empty bumper');
            assert.equal(debit, 0, 'Later empty contact must not spend energy');
            assert.equal(effect, 0, 'Later empty contact is passive');
            const firstBoost = samples.findIndex(value => value.vy > 3.5);
            const firstFall = samples.findIndex((value, index) => index > firstBoost && value.vy < -.1);
            assert.ok(firstBoost !== -1 && firstFall > firstBoost, 'Paid launch must rise and then fall before the empty return');
            const returns = samples.slice(firstFall).filter(value => value.vy > .05);
            assert.ok(returns.length > 0 && Math.max(...returns.map(value => value.vy)) < 2, 'Empty contact retains a small ordinary bounce');
            const pulses = history.reduce((total, value, index) => total + (value.value > .5 && (index === 0 || history[index - 1].value <= .5) ? 1 : 0), 0);
            assert.equal(pulses, 1, 'Empty return must not create a second powered ring');
        }
        await driver.reset();
        const restored = lastOf(observations);
        assert.deepEqual(bodyState(restored.bodies(0)!), built, 'Reset restores exact placed body state after saved construction reload');
        assert.equal(storedEnergy(energyStore(restored, restored.contactWorks(0)!.store())), 32);
        assert.equal(restored.contactWorks(0)!.occurrenceCount(), 0);
        assert.deepEqual(authoredState((await driver.save()).slot), authoredState(construction), 'Reset preserves the full authored construction, including bumper pose and strength');
        assert.equal(errors.length, 0, errors.join('\n'));
    } finally {
        await driver.close();
    }
}
test('CAT-015a paid default bumper conserves finite work and restores after Save/Load and Reset', {timeout:120000}, () => scenario(ToolKind.Basketball, 1100));
test('CAT-015a heavy payload receives partial affordable boost, then ordinary unpaid bounce', {timeout:120000}, () => scenario(ToolKind.Bowling, 3600));
