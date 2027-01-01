// What the playing tool concludes from the text on the screen. The sentences are those the player reads (ui/Workshop.cs, ui/WorkshopFallenParts.cs,
// ui/WorkshopRejectionWords.cs).
import assert from 'node:assert/strict';
import test from 'node:test';
import { CheckList, RunWords, changedShare, missingNames, partsNamed, runWords, saysConnected, saysFault } from './playtest-judgement.js';
import type { Fault, Watched } from './playtest-judgement.js';

for (const line of ['Back to building restores the starting arrangement.', 'Back to buiIding restores the starting arrangement', 'The Tennis ball fell off the bench.', '3 parts fell off the bench, 5 so far.',
    'Not solved yet: Switch was set off, but Lamp never came on. Press Back to building to change the machine.', 'Solved. That was the last lesson. Press Back to building; your machine is still there.',
    'Solved. Go on to the next lesson, or press Back to building; your machine is still there.']) {
    test(`a Run goes on: ${line}`, () => { assert.equal(runWords(line), RunWords.GoesOn); });
}
test('a Run that has had its time is over', () => {
    assert.equal(runWords('The Run is over after 30 s. Press Back to building to change the machine.'), RunWords.Over);
});

// Defect: a stopped Run passes, because its sentence is not on a list of faults or was not read.
for (const line of ['This device could not keep up with the machine. Press Back to building.', 'Something went wrong, and it was logged. Press Back to building.',
    'This machine is too large for this device. Take some parts away.', 'The machine no longer answers. Reload the page.', 'A sentence that nobody has told this tool about.', '']) {
    test(`a Run is not known to go on: "${line}"`, () => { assert.equal(runWords(line), RunWords.Unknown); });
}

for (const line of ['Something went wrong, and it was logged. Reload the page.', 'This lesson does not use this part.', 'The lesson does not allow this, so nothing changed.', 'There are no more of these parts to place.', 'Capacity must be between 60 and 14400 J.', 'Teeth must be a whole number between 8 and 60.', 'Two parts would start inside each other. Move one of them away.']) {
    test(`the player's edit was refused: ${line}`, () => { assert.equal(saysFault(line), true); });
}
// Defect: a lesson or an ordinary answer is taken for a fault because of one of its words.
for (const line of ['Connected: Battery to Flipper, Strike.', 'Capacity can be at most 14400 J, so it is set to that.', 'Drag the part to slide it, or choose Move or Turn.', 'Run the motor only briefly. The spring shoots the ball after it has stopped.']) {
    test(`the player builds on: ${line}`, () => { assert.equal(saysFault(line), false); });
}

test('the game made the connection', () => { assert.equal(saysConnected('Connected: Battery to Flipper, Strike.'), true); });
for (const line of ['These are already connected.', 'This part is no longer there, so nothing was connected.', 'Disconnected: Battery from Flipper, Strike.', '']) {
    test(`the game did not make the connection: "${line}"`, () => { assert.equal(saysConnected(line), false); });
}

const gates = ['Both gate', 'Either gate', 'Neither gate', 'Not both gate'];
test('a parts list that shows every part misses none, however often its pages overlap', () => {
    assert.deepEqual(missingNames(['Not both gate', 'Both gate', 'Neither gate', 'Either gate', 'Either gate', 'Neither gate'], gates), []);
});
test('one part does not stand for another whose name ends its own', () => {
    assert.deepEqual(missingNames(['Both gate', 'Neither gate', 'Neither gate', 'Not both gate'], gates), ['Either gate']);
});
// Defect: a misread row is counted for a part that the list may not show.
for (const row of ['O Either gate', 'Heither gate']) {
    test(`"${row}" can be two parts, so it stands for neither`, () => {
        assert.deepEqual(missingNames(['Either gate', row], ['Either gate', 'Neither gate']), ['Neither gate']);
        assert.deepEqual(missingNames(['Neither gate', row], ['Either gate', 'Neither gate']), ['Either gate']);
    });
}
test('a row is known with its icon read as letters and with one wrong letter', () => {
    assert.deepEqual(missingNames(['OI Fan', 'Tennis bail'], ['Fan', 'Tennis ball', 'Wall']), ['Wall']);
});

const shelf = ['Fan', 'Hook', 'Clear pipe', 'Large clear pipe'].map(name => ({ name }));
test('the parts to film are found by their names, in the order asked for', () => {
    assert.deepEqual(partsNamed('Hook, clear pipe', shelf).map(part => part.name), ['Hook', 'Clear pipe']);
});
// Defect: a wrong name films nothing, or another part, and the playtest says nothing of it.
for (const [list, wrong] of [['Fan,Hok', 'Hok'], ['pipe', 'pipe'], ['Fan,', ''], ['', '']]) {
    test(`"${list}" names a part that the list does not have`, () => {
        assert.throws(() => partsNamed(list, shelf), (error: Error) => error.message.includes(`"${wrong}"`) && error.message.includes('Large clear pipe'));
    });
}

const picture = (...greys: readonly number[]): Uint8Array => Uint8Array.from(greys.flatMap(grey => [grey, grey, grey, 255]));
test('the changed share counts the pixels that visibly differ, and not the faint noise of a compressed frame', () => {
    assert.equal(changedShare(picture(10, 10, 10, 10), picture(10, 14, 10, 200)), 0.25);
    assert.equal(changedShare(picture(10, 200), picture(10, 200)), 0);
});
test('pictures of different sizes are not compared', () => { assert.throws(() => changedShare(picture(10), picture(10, 10)), /differ in size/u); });

/** A player whose faults and console problems the test feeds in, some of them only while the bench is put back. */
class FedPlayer implements Watched {
    readonly faults: Fault[] = [];
    readonly consoleProblems: string[] = [];
    building = true;
    private readonly duringReset: string | undefined;
    constructor(duringReset?: string) { this.duringReset = duringReset; }
    async shot(): Promise<void> { /* no picture is needed */ }
    isBuilding(): Promise<boolean> { return Promise.resolve(this.building); }
    reset(): Promise<void> { this.building = true; if (this.duringReset !== undefined) this.consoleProblems.push(this.duringReset); return Promise.resolve(); }
}
const passes = (): Promise<string> => Promise.resolve('as it should');
const results = (list: CheckList): (string | boolean)[][] => list.checks.map(({ name, passed }) => [name, passed]);

test('a problem that arrives while the bench is put back fails the next check', async () => {
    const player = new FedPlayer('late'), list = new CheckList();
    await list.check(player, 'first', () => { player.building = false; return Promise.resolve('left running'); });
    await list.check(player, 'second', passes);
    list.finish([player]);
    assert.deepEqual(results(list), [['first', true], ['second', false]]);
});
test('a problem that arrives after the last check still fails the report', async () => {
    const player = new FedPlayer(), list = new CheckList();
    await list.check(player, 'only', passes);
    player.faults.push({ after: 'closing', line: 'Something went wrong' });
    list.finish([player]);
    assert.deepEqual(results(list), [['only', true], ['after the last check', false]]);
});
test('a problem fails one check and not the ones after it', async () => {
    const player = new FedPlayer(), list = new CheckList();
    await list.check(player, 'first', () => { player.consoleProblems.push('at once'); return Promise.resolve('done'); });
    await list.check(player, 'second', passes);
    list.finish([player]);
    assert.deepEqual(results(list), [['first', false], ['second', true]]);
});
