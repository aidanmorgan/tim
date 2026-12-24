// Plays the game as a person would and writes a report with pictures. macOS and installed Chrome only.
//   node tools/e2e/playtest.ts                          build and publish this tree, serve it, play it
//   node tools/e2e/playtest.ts --bundle <AppBundle>     serve a published bundle and play it
//   node tools/e2e/playtest.ts --url <address>          play a served game, such as the live site
// Add --smoke for the short check before a push, --part <id> (repeatable) to look closely at a part, --out <directory> for the report.
// --profile <directory> keeps the browser profile between runs: play before a deployment and again after it to be a returning player.
// It exits 1 when any check fails: a wrong result, any fault text on the status line, or any console, page or network problem.
import { spawn, spawnSync } from 'node:child_process';
import type { ChildProcess } from 'node:child_process';
import { mkdirSync, mkdtempSync, readFileSync, writeFileSync } from 'node:fs';
import { createServer } from 'node:net';
import type { AddressInfo } from 'node:net';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseArgs } from 'node:util';
import { Player, shippedParts } from './playtest-player.ts';
import type { Region } from './playtest-player.ts';

interface Check { readonly name: string; readonly passed: boolean; readonly detail: string; readonly picture: string }

const repository = new URL('../../', import.meta.url), root = fileURLToPath(repository);
const { values: options } = parseArgs({ options: {
    url: { type: 'string' }, bundle: { type: 'string' }, out: { type: 'string' }, profile: { type: 'string' },
    part: { type: 'string', multiple: true, default: [] }, smoke: { type: 'boolean', default: false },
} });
if (options.url !== undefined && options.bundle !== undefined) throw new Error('Give --url or --bundle, not both.');
const parts = shippedParts(repository);
for (const id of options.part) if (!parts.some(part => part.Metadata.Id === id)) throw new Error(`No shipped part is called ${id}.`);
const output = resolve(options.out ?? join(root, '.tools', 'playtest', new Date().toISOString().replace(/[:.]/g, '-')));
mkdirSync(output, { recursive: true });

function publish(): string {
    const project = 'CuriousContraptions.web/CuriousContraptions.web.csproj';
    for (const args of [['restore', project, '--disable-parallel'], ['publish', project, '-c', 'Release', '--nologo', '-p:PlaytestDiagnostics=false'], ['build', 'tools/Preview']])
        if (spawnSync('dotnet', args, { cwd: root, stdio: 'inherit' }).status !== 0) throw new Error(`dotnet ${args.join(' ')} failed.`);
    return join(root, 'CuriousContraptions.web', 'AppBundle');
}
async function freePort(): Promise<number> {
    const probe = createServer();
    await new Promise<void>(ready => { probe.listen(0, '127.0.0.1', ready); });
    const { port } = probe.address() as AddressInfo;
    await new Promise(closed => { probe.close(closed); });
    return port;
}
async function serve(bundle: string): Promise<{ readonly url: string; readonly server: ChildProcess }> {
    const port = await freePort();
    const server = spawn('dotnet', ['run', '--project', 'tools/Preview', '--no-build', '--', resolve(bundle), String(port)], { cwd: root, detached: true, stdio: ['ignore', 'pipe', 'inherit'] });
    await new Promise<void>((ready, refused) => {
        server.stdout.on('data', (chunk: Buffer) => { if (chunk.includes('Now listening on')) ready(); });
        server.once('exit', code => { refused(new Error(`The preview server stopped with code ${code}. Build it first: dotnet build tools/Preview.`)); });
    });
    return { url: `http://127.0.0.1:${port}/`, server };
}

const checks: Check[] = [];
/** Every player opened, so its browser is closed however the play-through ends. */
const opened: Player[] = [];
/** One check: it fails on a thrown error, on a fault the status line showed during it, and on any new console problem. */
async function check(player: Player, name: string, action: () => Promise<string>): Promise<void> {
    const faults = player.faults.length, problems = player.consoleProblems.length;
    let detail = '', passed = true;
    try { detail = await action(); } catch (error) { passed = false; detail = error instanceof Error ? error.message : String(error); }
    const picture = `${String(checks.length + 1).padStart(2, '0')}-${name.replace(/[^a-z0-9]+/gi, '-')}`;
    await player.shot(picture);
    const seen = [...player.faults.slice(faults).map(fault => `after ${fault.after} the game said "${fault.line}"`), ...player.consoleProblems.slice(problems)];
    checks.push({ name, passed: passed && seen.length === 0, detail: [detail, ...seen].join('; '), picture: `${picture}.png` });
    console.log(`${passed && seen.length === 0 ? 'ok  ' : 'FAIL'} ${name}: ${[detail, ...seen].join('; ')}`);
    // A stopped bench is stopped by the player, so one fault does not fail every later check.
    if (!await player.isBuilding()) await player.reset();
}
function expect(holds: boolean, problem: string): void { if (!holds) throw new Error(problem); }
const around = (x: number, y: number): Region => { const [left, top] = Player.screen(x, y); return { x: left - 22, y: top - 22, width: 44, height: 44 }; };

/** A ball presses a switch that lights a lamp: something falls, a signal travels and a picture answers. */
async function buildSignalMachine(player: Player): Promise<void> {
    const plate = await player.place('switch', -3, 0.6), lamp = await player.place('lamp', 0, 1);
    await player.place('ball', -3, 4);
    await player.connect(plate, 'ActivationOut', lamp, 'ActivationIn');
    await player.key('Escape');
}
async function runSignalMachine(player: Player): Promise<string> {
    const built = await player.look(), dark = await player.look(around(0, 1));
    await player.run();
    await player.wait(2500);
    const lit = await player.difference(dark, await player.look(around(0, 1)));
    const frames = await player.framesPerSecond();
    await player.checkStatus('running the machine');
    await player.shot('machine-running');
    await player.reset();
    await player.key('Escape');
    const left = await player.difference(built, await player.look());
    expect(lit > 0.2, `The lamp did not light (${(lit * 100).toFixed(0)}% of its picture changed).`);
    expect(left < 0.002, `Reset left ${(left * 100).toFixed(2)}% of the picture changed.`);
    return `the ball lit the lamp and Reset restored the bench; about ${frames.toFixed(0)} frames a second`;
}

/** Loads the saved machine on a newly opened page. Loading shows the 3D view, so the front view is chosen afterwards. */
async function loadSaved(player: Player, built: Buffer): Promise<void> {
    const said = await player.menuTop('Load');
    await player.frontView();
    const left = await player.difference(built, await player.look());
    expect(left < 0.01, `After Load, ${(left * 100).toFixed(2)}% of the picture differs from the saved machine; the game said "${said}".`);
}

/** One lesson of each goal kind, built where the lesson's own answer puts the parts. */
const solutions: Readonly<Record<string, (player: Player) => Promise<void>>> = {
    'First principles': async player => {
        await player.tilt(await player.place('ramp', -3.4, 4.3), -20);
        await player.tilt(await player.place('ramp', -0.7, 2.7), -20);
    },
    'Wait for it': async player => {
        const delay = await player.place('delay', 0, 1);
        await player.connect(player.existing('switch', -3, 1), 'ActivationOut', delay, 'ActivationIn');
        await player.connect(delay, 'ActivationOut', player.existing('lamp', 3, 1), 'ActivationIn');
    },
    'A change of lift': async player => { await player.place('bowling', 0, 6.5); },
};
async function solve(player: Player, title: string): Promise<string> {
    await player.chooseLevel(title);
    await player.frontView();
    await solutions[title](player);
    await player.run();
    const solved = await player.watchForSolved(12);
    await player.shot(`lesson-${title.replace(/[^a-z]/gi, '')}`);
    await player.checkStatus(`running ${title}`);
    await player.reset();
    expect(solved, 'The machine ran but the game never said it was solved.');
    return 'solved';
}
const shippedLessons = (): readonly string[] =>
    (JSON.parse(readFileSync(new URL('content/puzzles.json', repository), 'utf8')) as { title: string; placements?: unknown }[])
        .filter(lesson => lesson.placements !== undefined).map(lesson => lesson.title);

/** Opens the game and records whether it became ready; null when it did not, so the report still says so. */
async function visit(address: string, profile: string, name: string): Promise<Player | null> {
    const started = Date.now();
    let player: Player;
    try { player = await Player.open(address, profile, parts, output); }
    catch (error) {
        const detail = `The game did not load: ${error instanceof Error ? error.message : String(error)}`;
        checks.push({ name, passed: false, detail, picture: 'did-not-load.png' });
        console.log(`FAIL ${name}: ${detail}`);
        return null;
    }
    opened.push(player);
    const seconds = (Date.now() - started) / 1000;
    await check(player, name, async () => { await player.checkStatus('loading'); expect(player.consoleProblems.length === 0, player.consoleProblems.join('; ')); return `ready in ${seconds.toFixed(0)} s`; });
    return player;
}

async function play(address: string): Promise<void> {
    const profile = options.profile === undefined ? mkdtempSync(join(tmpdir(), 'playtest-profile-')) : resolve(options.profile);
    const player = await visit(address, profile, options.profile === undefined ? 'first visit' : 'visit with the kept profile');
    if (player === null) return;
    let machine: Buffer = Buffer.alloc(0);
    if (options.profile !== undefined) await check(player, 'Shift+Reload', async () => {
        try { await player.hardReload(); return 'ready again'; }
        catch {
            await player.shot('shift-reload-failed');
            await player.reload();
            throw new Error('The game did not start after Shift+Reload; an ordinary reload then started it.');
        }
    });
    if (!options.smoke) await check(player, 'palette', async () => {
        const missing = await player.missingFromPalette();
        expect(missing.length === 0, `Not found in the palette: ${missing.join(', ')}`);
        return `all ${parts.length} shipped parts are offered`;
    });
    await player.frontView();
    await check(player, 'build a machine', async () => { await buildSignalMachine(player); return 'placed and connected'; });
    await check(player, 'run and reset', async () => runSignalMachine(player));
    if (!options.smoke) {
        await check(player, 'save, reload, load', async () => {
            const built = machine = await player.look();
            const saved = await player.menuTop('Save');
            expect(/saved/i.test(saved), `Save said: ${saved}`);
            await player.reload();
            await loadSaved(player, built);
            return 'the saved machine came back';
        });
        await check(player, 'the loaded machine runs', async () => runSignalMachine(player));
        await check(player, 'edits', async () => {
            const before = await player.look();
            let ramp = await player.place('ramp', 3, 5);
            await player.tilt(ramp, 15);
            ramp = await player.move(ramp, 4, 3);
            await player.select(ramp);
            const weight = await player.place('weight', 3, 7);
            await player.remove(weight);
            await player.remove(ramp);
            await player.key('Escape');
            const left = await player.difference(before, await player.look());
            expect(left < 0.002, `Placing, tilting, moving and removing left ${(left * 100).toFixed(2)}% of the picture changed.`);
            await player.undo();
            await player.key('Escape');
            expect(await player.difference(before, await player.look()) > 0.002, 'Undo did not bring the removed ramp back.');
            return 'placed, tilted, moved, removed and undone';
        });
    }
    for (const id of options.part) await check(player, `part ${id}`, async () => {
        const empty = await player.look();
        const placed = await player.place(id, 0, 3);
        await player.key('Escape');
        const built = await player.look();
        expect(await player.difference(empty, built) > 0, 'Nothing appeared on the bench.');
        await player.run();
        for (const moment of [1, 2, 3]) { await player.wait(500); await player.shot(`part-${id}-${moment}`); }
        await player.checkStatus(`running ${id}`);
        await player.reset();
        await player.key('Escape');
        const left = await player.difference(built, await player.look());
        expect(left < 0.002, `Reset left ${(left * 100).toFixed(2)}% of the picture changed.`);
        await player.remove(placed);
        return 'placed, ran, reset and removed; judge its motion from the pictures';
    });
    if (options.smoke) await check(player, 'open a lesson', async () => { await player.chooseLevel('First principles'); return 'opened'; });
    else {
        for (const title of shippedLessons()) await check(player, `open ${title}`, async () => { await player.chooseLevel(title); return 'opened'; });
        for (const title of Object.keys(solutions)) await check(player, `solve ${title}`, async () => solve(player, title));
    }
    await player.close();
    if (!options.smoke) {
        const again = await visit(address, profile, 'second visit');
        if (again === null) return;
        await check(again, 'the saved machine on the second visit', async () => {
            await loadSaved(again, machine);
            return 'still there';
        });
        await again.close();
    }
}

const served = options.url === undefined ? await serve(options.bundle ?? publish()) : null;
const address = options.url ?? served?.url ?? '';
try { await play(address); }
catch (error) {
    // The game could not be played on from here; the report keeps what was found before.
    const detail = error instanceof Error ? error.message : String(error);
    checks.push({ name: 'play on to the end', passed: false, detail, picture: '' });
    console.log(`FAIL play on to the end: ${detail}`);
} finally {
    for (const player of opened) await player.close(); if (served?.server.pid !== undefined) process.kill(-served.server.pid); }
const failed = checks.filter(entry => !entry.passed);
writeFileSync(join(output, 'report.md'), [
    `# Playtest: ${failed.length === 0 ? 'passed' : `${failed.length} of ${checks.length} checks failed`}`, '',
    `Address: ${address}`, '', '| Check | Result | What happened | Picture |', '| --- | --- | --- | --- |',
    ...checks.map(entry => `| ${entry.name} | ${entry.passed ? 'pass' : 'FAIL'} | ${entry.detail.replaceAll('|', '/').replaceAll('\n', ' ')} | ${entry.picture} |`), '',
].join('\n'));
console.log(`${checks.length - failed.length} of ${checks.length} checks passed. Report: ${join(output, 'report.md')}`);
process.exitCode = failed.length === 0 ? 0 : 1;
