// What the playing tool concludes from the text on the screen. The sentences are those the player reads (ui/Workshop.cs, ui/WorkshopFallenParts.cs,
// ui/WorkshopRejectionWords.cs).
import assert from 'node:assert/strict';
import test from 'node:test';
import { CheckList, RunWords, missingNames, runWords, saysFault } from './playtest-judgement.js';
import type { Fault, Watched } from './playtest-judgement.js';

for (const line of ['Back to building restores the starting arrangement.', 'Back to buiIding restores the starting arrangement', 'The Tennis ball fell off the bench.', '3 parts fell off the bench, 5 so far.'])
    test(`a Run goes on: ${line}`, () => { assert.equal(runWords(line), RunWords.GoesOn); });
test('a Run that has had its time is over', () => {
    assert.equal(runWords('The Run is over after 30 s. Press Back to building to change the machine.'), RunWords.Over);
});

// Defect: a stopped Run passes, because its sentence is not on a list of faults or was not read.
for (const line of ['This device could not keep up with the machine. Press Back to building.', 'Something went wrong, and it was logged. Press Back to building.',
    'This machine is too large for this device. Take some parts away.', 'The machine no longer answers. Reload the page.', 'A sentence that nobody has told this tool about.', ''])
    test(`a Run is not known to go on: "${line}"`, () => { assert.equal(runWords(line), RunWords.Unknown); });

test('an answer to an edit that names a defect is a fault, and an ordinary answer is not', () => {
    assert.deepEqual(['Something went wrong, and it was logged. Reload the page.', 'That does not fit: the Ramp would overlap the Wall.', 'Connected.', 'Drag the part to slide it, or choose Move or Turn.'].map(saysFault), [true, true, false, false]);
});

const gates = ['Both gate', 'Either gate', 'Neither gate', 'Not both gate'];
test('a parts list that shows every part misses none, however often its pages overlap', () => {
    assert.deepEqual(missingNames(['Not both gate', 'Both gate', 'Neither gate', 'Either gate', 'Either gate', 'Neither gate'], gates), []);
});
test('one part does not stand for another whose name ends its own', () => {
    assert.deepEqual(missingNames(['Both gate', 'Neither gate', 'Neither gate', 'Not both gate'], gates), ['Either gate']);
});
test('a row is known with its icon read as letters and with one wrong letter', () => {
    assert.deepEqual(missingNames(['OI Fan', 'Tennis bail'], ['Fan', 'Tennis ball', 'Wall']), ['Wall']);
});

/** A player whose faults and console problems the test feeds in, some of them only while the bench is put back. */
class FedPlayer implements Watched {
    readonly faults: Fault[] = [];
    readonly consoleProblems: string[] = [];
    building = true;
    private readonly duringReset: string | undefined;
    constructor(duringReset?: string) { this.duringReset = duringReset; }
    async shot(): Promise<void> { /* no picture is needed */ }
    async isBuilding(): Promise<boolean> { return this.building; }
    async reset(): Promise<void> { this.building = true; if (this.duringReset !== undefined) this.consoleProblems.push(this.duringReset); }
}
const passes = async () => 'as it should';
const results = (list: CheckList) => list.checks.map(({ name, passed }) => [name, passed]);

test('a problem that arrives while the bench is put back fails the next check', async () => {
    const player = new FedPlayer('late'), list = new CheckList();
    await list.check(player, 'first', async () => { player.building = false; return 'left running'; });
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
    await list.check(player, 'first', async () => { player.consoleProblems.push('at once'); return 'done'; });
    await list.check(player, 'second', passes);
    list.finish([player]);
    assert.deepEqual(results(list), [['first', false], ['second', true]]);
});
