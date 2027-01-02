// What the playing tool concludes from the text on the screen. The sentences are those the player reads (ui/Workshop.cs, ui/WorkshopFallenParts.cs,
// ui/WorkshopRejectionWords.cs).
import assert from 'node:assert/strict';
import test from 'node:test';
import { CheckList, LinkEnd, RunWords, anythingMoved, changedShare, connectionFault, filmWords, missingNames, mostChanged, partsNamed, runWords, saysConnected, saysFault, saysNoRun } from './playtest-judgement.js';
import type { Fault, Filmed, Watched } from './playtest-judgement.js';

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

// Defect: a slow device's Run is given up while the game still prepares it, because its sentence names the reload of the page.
for (const line of ['The machine is still being prepared. Press Back to building in the Menu, or reload the page if that does not help.',
    'This takes longer than usual. Back to building in the Menu asks to cancel it, but it may still be carried out.', 'Choose a part to place it, or a tool at the top to connect parts.', '']) {
    test(`a Run may still come: "${line}"`, () => { assert.equal(saysNoRun(line), false); });
}
for (const line of ['This machine is too large for this device. Take some parts away.', 'The machine no longer answers. Reload the page. Your machine is kept.']) {
    test(`no Run will come: ${line}`, () => { assert.equal(saysNoRun(line), true); });
}

test('the game made the connection', () => { assert.equal(saysConnected('Connected: Battery to Flipper, Strike.'), true); });
for (const line of ['These are already connected.', 'This part is no longer there, so nothing was connected.', 'Disconnected: Battery from Flipper, Strike.', '']) {
    test(`the game did not make the connection: "${line}"`, () => { assert.equal(saysConnected(line), false); });
}

const toFlipper = ['Battery', 'Flipper'] as const, toBelt = ['Conveyor belt', 'Clutch'] as const;
// Defect: marks move, a wire meant for one point lands on another of the same part, and the film still passes.
const strike = { end: LinkEnd.Takes, words: 'Flipper, Strike' }, clutchOut = { end: LinkEnd.Gives, words: 'Clutch' };
test('the connection reached the point that was meant', () => {
    assert.equal(connectionFault('Connected: Battery to Flipper, Strike.', toFlipper, [strike]), undefined);
});
test('letters that text recognition confuses do not make it another point', () => {
    assert.equal(connectionFault('Connected: Battery to FIipper, Strlke.', toFlipper, [strike]), undefined);
});
test('another point of the same part is a fault that names both', () => {
    const fault = connectionFault('Connected: Battery to Flipper, Power in.', toFlipper, [strike]) ?? '';
    assert.match(fault, /Flipper, Strike.*Flipper, Power in/u);
});
test('a point whose name begins with the one meant is another point', () => {
    assert.notEqual(connectionFault('Connected: Battery to Flipper, Strike back.', toFlipper, [strike]), undefined);
});
test('a line without the name of the point does not show that it was reached', () => {
    assert.notEqual(connectionFault('Connected: Battery to Flipper.', toFlipper, [strike]), undefined);
});
test('a point without a name on the line is known by the end it stands at', () => {
    assert.equal(connectionFault('Connected: Clutch to Conveyor belt.', toBelt, [clutchOut]), undefined);
    assert.notEqual(connectionFault('Connected: Conveyor belt to Clutch.', toBelt, [clutchOut]), undefined);
});
test('the giving end can have a named point too', () => {
    assert.equal(connectionFault('Connected: Docking lift, Power when up, to Lamp.', ['Lamp', 'Docking lift'], [{ end: LinkEnd.Gives, words: 'Docking lift, Power when up' }]), undefined);
});
test('a connection of which no point was meant only has to be made between the two parts, whichever the game names first', () => {
    assert.equal(connectionFault('Connected: Battery to Lamp.', ['Battery', 'Lamp'], []), undefined);
    assert.equal(connectionFault('Connected: Battery to Flipper, Strike.', ['Flipper', 'Battery'], []), undefined);
    assert.notEqual(connectionFault('These are already connected.', ['Battery', 'Lamp'], []), undefined);
});
// Defect: the wire under the pointer, which the page names in place of its answer, is taken for the connection that was just asked for.
for (const line of ['Power wire: Battery to Flipper, Strike. Click to choose it.', 'Power wire: Battery to Lamp. Click to choose it.']) {
    test(`a wire that lies under the pointer is not the answer: ${line}`, () => {
        assert.notEqual(connectionFault(line, toFlipper, []), undefined);
        assert.notEqual(connectionFault(line, toFlipper, [strike]), undefined);
    });
}
// Defect: a click misses its part, another pair is joined, and the film still passes.
for (const line of ['Connected: Battery to Lamp.', 'Connected: Lamp to Flipper, Strike.', 'Connected: Battery to Battery.', 'Connected: Battery to Flipper guard.', 'Connected: Battery']) {
    test(`another pair of parts is not the connection that was meant: ${line}`, () => {
        assert.match(connectionFault(line, toFlipper, []) ?? '', /join Battery and Flipper/u);
    });
}
// Defect: the click on the first Weight missed, the rope holds nothing there, and the film still passes.
test('a rope from a Weight over a Pulley to another Weight is told by its last leg', () => {
    assert.equal(connectionFault('Connected: Pulley to Weight.', ['Pulley', 'Weight'], []), undefined);
    assert.equal(connectionFault('Connected: Pulley to Weight. Click Weight again to go on from there.', ['Pulley', 'Weight'], []), undefined);
});
for (const line of ['Connected: Pulley to Weight. The other end is still loose at Pulley.', 'Connected: Weight to Pulley. The rope ends loose at Pulley.',
    'Connected: Pulley to Weight. Both ends are still loose.', 'The rope runs over Pulley. Choose where it goes on. Escape leaves the end loose.']) {
    test(`a rope with a loose end is not the connection that was meant: ${line}`, () => {
        assert.notEqual(connectionFault(line, ['Pulley', 'Weight'], []), undefined);
    });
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

// The place of the clock: the sky while the player builds and while a Run is waited for, and the pale clock with its dark figures in a Run.
const sky = picture(190, 190, 190, 190), clock = picture(240, 240, 40, 240);
const filmed = (...frames: readonly (readonly [clock: Uint8Array, bench: Uint8Array])[]): Filmed => ({
    count: frames.length, clock: index => Promise.resolve(frames[index][0]), bench: index => Promise.resolve(frames[index][1]),
});
// Defect: a part that stands still seems to move (half of this picture), because the press, and not the clock, counts as the start, and
// the guide lines of Build (90) are then on the picture that the Run is compared with.
test('a Run that waits after the press has not begun, so guide lines that go later are no movement', async () => {
    const still = picture(10, 10, 10, 10), guided = picture(10, 90, 90, 10);
    assert.equal((await mostChanged(filmed([sky, guided], [sky, guided], [sky, guided], [clock, still], [clock, still]))).changed, 0);
});
test('the still shows the frame that differs most from the start of the Run', async () => {
    const start = picture(10, 10, 10, 10);
    const clip = filmed([sky, start], [clock, start], [clock, picture(10, 90, 10, 10)], [clock, picture(10, 90, 90, 10)], [clock, picture(10, 90, 10, 10)]);
    assert.deepEqual(await mostChanged(clip), { index: 3, changed: 0.5 });
});
test('a clip without the clock does not show a Run', async () => {
    await assert.rejects(mostChanged(filmed([sky, picture(10)], [sky, picture(90)])), /does not show the Run begin/u);
});

// The bench's picture has 775200 pixels. Defect: a part that stays still passes as moving, or the small dial of a Motor (some 560 pixels) as still.
test('the noise of a clip is no movement, and the turning dial of a Motor is', () => {
    assert.equal(anythingMoved(40 / 775_200), false);
    assert.equal(anythingMoved(560 / 775_200), true);
});
test('a part that had to move and stayed still fails', () => { assert.throws(() => filmWords({ words: 'wired to a Battery', mustMove: true }, 0), /Nothing moved: wired to a Battery/u); });
test('a part shown alone passes, and its line says so', () => { assert.match(filmWords({ words: 'no set-up: shown alone', mustMove: false }, 0), /shown alone; 0\.00%/u); });
test('the line says that the ball which strikes a part is in the measured change', () => {
    assert.match(filmWords({ words: 'under a Basketball', mustMove: true, mover: 'Basketball' }, 0.0123), /1\.23% .*the Basketball itself included/u);
});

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
