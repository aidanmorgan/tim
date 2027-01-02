// Plays the game as a person would and writes a report with pictures. macOS and installed Chrome only. Node does not run enums itself, so
// tsx, the TypeScript loader of the browser suites, runs it: here <tsx> stands for `npx --yes --package=tsx@4.23.15 tsx`.
//   <tsx> tools/e2e/playtest.ts                          build and publish this tree, serve it, play it
//   <tsx> tools/e2e/playtest.ts --bundle <AppBundle>     serve a published bundle and play it
//   <tsx> tools/e2e/playtest.ts --url <address>          play a served game, such as the live site; its parts are still expected from this tree
// Add --smoke for the short check before a push, --part <id> (repeatable) to look closely at a part, --out <directory> for the report.
// --film "<name>,<name>" films a Run of each part named as in the parts list; the clips and a still of each go beside the report.
// --profile <directory> keeps the browser profile between runs: play before a deployment and again after it to be a returning player.
// It exits 1 when any check fails: a wrong result, any fault text on the status line, a Run that is not known to go on, or any console,
// page or network problem.
import { spawn, spawnSync } from 'node:child_process';
import type { ChildProcess } from 'node:child_process';
import { once } from 'node:events';
import { mkdirSync, mkdtempSync, statSync, writeFileSync } from 'node:fs';
import { createServer } from 'node:net';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseArgs } from 'node:util';
import { CheckList, filmWords, partsNamed } from '../runtime/playtest-judgement.ts';
import { Axis } from './playtest-camera.ts';
import { filmPart } from './playtest-films.ts';
import type { Film } from './playtest-films.ts';
import { ConnectionTool, MenuButton, Player, lessonTitles, shippedParts } from './playtest-player.ts';
import type { Placed } from './playtest-player.ts';

const repository = new URL('../../', import.meta.url), root = fileURLToPath(repository);
const { values: options } = parseArgs({ options: {
    url: { type: 'string' }, bundle: { type: 'string' }, out: { type: 'string' }, profile: { type: 'string' },
    part: { type: 'string', multiple: true, default: [] }, film: { type: 'string' }, smoke: { type: 'boolean', default: false },
} });
if (options.url !== undefined && options.bundle !== undefined) throw new Error('Give --url or --bundle, not both.');
const parts = shippedParts(repository);
for (const id of options.part) if (!parts.some(part => part.id === id)) throw new Error(`No shipped part is called ${id}.`);
const toFilm = options.film === undefined ? [] : partsNamed(options.film, parts), films: Film[] = [];
const output = path.resolve(options.out ?? path.join(root, '.tools', 'playtest', new Date().toISOString().replaceAll(/[:.]/gu, '-')));
mkdirSync(output, { recursive: true });

function git(...args: readonly string[]): string {
    const { status, stdout, stderr } = spawnSync('git', args, { cwd: root, encoding: 'utf8' });
    if (status !== 0) throw new Error(`git ${args.join(' ')} failed: ${stderr}`);
    return stdout.trim();
}
/** Where the expected parts and lessons come from. A served game can be of another commit, so an old tree must be seen here. */
function sourceOfExpectations(): string {
    const changed = git('status', '--porcelain', '--', 'elements', 'content') === '' ? '' : ', with uncommitted changes in elements or content';
    const built = statSync(new URL('./elements/elements.bundle.json', repository)).mtime.toISOString();
    return `${parts.length} parts and ${lessonTitles.length} lessons expected from commit ${git('log', '-1', '--format=%H of %cI')}${changed}; the part list was built at ${built}`;
}
const expected = sourceOfExpectations();
console.log(expected);

function publish(): string {
    const project = 'CuriousContraptions.web/CuriousContraptions.web.csproj';
    for (const args of [['restore', project, '--disable-parallel'], ['publish', project, '-c', 'Release', '--nologo', '-p:PlaytestDiagnostics=false'], ['build', 'tools/Preview']]) {
        if (spawnSync('dotnet', args, { cwd: root, stdio: 'inherit' }).status !== 0) throw new Error(`dotnet ${args.join(' ')} failed.`);
    }
    return path.join(root, 'CuriousContraptions.web', 'AppBundle');
}
async function freePort(): Promise<number> {
    const probe = createServer();
    probe.listen(0, '127.0.0.1');
    await once(probe, 'listening');
    const address = probe.address();
    probe.close();
    await once(probe, 'close');
    if (address === null || typeof address === 'string') throw new Error('The system gave the preview server no port.');
    return address.port;
}
async function serve(bundle: string): Promise<{ readonly url: string; readonly server: ChildProcess }> {
    const port = await freePort();
    const server = spawn('dotnet', ['run', '--project', 'tools/Preview', '--no-build', '--', path.resolve(bundle), String(port)], { cwd: root, detached: true, stdio: ['ignore', 'pipe', 'inherit'] });
    const listening = Promise.withResolvers<string>();
    server.stdout.on('data', (chunk: Buffer) => { if (chunk.includes('Now listening on')) listening.resolve(`http://127.0.0.1:${port}/`); });
    server.once('exit', code => { listening.reject(new Error(`The preview server stopped with code ${code}. Build it first: dotnet build tools/Preview.`)); });
    return { url: await listening.promise, server };
}

const list = new CheckList();
/** Every player opened, so its browser is closed however the play-through ends. */
const opened: Player[] = [];
const check = async (player: Player, name: string, action: () => Promise<string>): Promise<void> => { await list.check(player, name, action); };
function expect(holds: boolean, problem: string): void { if (!holds) throw new Error(problem); }

/** A ball presses a switch that lights a lamp: something falls, a signal travels and a picture answers. Returns the lamp. */
async function buildSignalMachine(player: Player): Promise<Placed> {
    const plate = await player.place('switch', -3, 0.6), lamp = await player.place('lamp', 0, 1);
    await player.place('ball', -3, 4);
    await player.connect(ConnectionTool.Signal, plate, lamp);
    await player.key('Escape');
    return lamp;
}
async function runSignalMachine(player: Player, lamp: Placed): Promise<string> {
    const [x, y] = player.spot(lamp), globe = { x: x - 22, y: y - 22, width: 44, height: 44 };
    const built = await player.look(), dark = await player.look(globe);
    await player.run();
    await player.wait(2500);
    const lit = await player.difference(dark, await player.look(globe));
    const frames = await player.framesPerSecond();
    await player.checkRun('running the machine');
    await player.shot('machine-running');
    await player.reset();
    await player.key('Escape');
    const left = await player.difference(built, await player.look());
    expect(lit > 0.2, `The lamp did not light (${(lit * 100).toFixed(0)}% of its picture changed).`);
    expect(left < 0.002, `Reset left ${(left * 100).toFixed(2)}% of the picture changed.`);
    return `the ball lit the lamp and Reset restored the bench; about ${frames.toFixed(0)} frames a second`;
}

/** Loads the newest save on a newly opened page. Reset camera shows it as it was shown when it was saved. */
async function loadSaved(player: Player, built: Buffer): Promise<void> {
    await player.menuTop(MenuButton.Load);
    await player.key('Enter'); // The list opens with its first row chosen.
    await player.menuTop(MenuButton.ResetCamera);
    const left = await player.difference(built, await player.look());
    expect(left < 0.01, `After Load, ${(left * 100).toFixed(2)}% of the picture differs from the saved machine.`);
}

/** One lesson of each goal kind, built where the lesson's own answer puts the parts. */
const solutions: Readonly<Record<string, (player: Player) => Promise<void>>> = {
    'First principles': async player => {
        await player.turn(await player.place('ramp', -3.4, 4.3), Axis.Z, -20);
        await player.turn(await player.place('ramp', -0.7, 2.7), Axis.Z, -20);
    },
    'Wait for it': async player => {
        const delay = await player.place('delay', 0, 1);
        await player.connect(ConnectionTool.Signal, player.existing('switch', -3, 1), delay);
        await player.connect(ConnectionTool.Signal, delay, player.existing('lamp', 3, 1));
    },
    'A change of lift': async player => { await player.place('bowling', 0, 6.5); },
};
async function solve(player: Player, title: string): Promise<string> {
    await player.chooseLevel(title);
    await solutions[title](player);
    await player.run();
    const solved = await player.watchForSolved(12);
    await player.shot(`lesson-${title.replaceAll(/[^a-z]/giu, '')}`);
    await player.checkRun(`running ${title}`);
    await player.reset();
    expect(solved, 'The machine ran but the game never said it was solved.');
    return 'solved';
}

/** Opens the game and records whether it became ready; null when it did not, so the report still says so. */
async function visit(address: string, profile: string, name: string): Promise<Player | null> {
    const started = Date.now();
    let player: Player;
    try { player = await Player.open(address, profile, parts, output); }
    catch (error) {
        const detail = `The game did not load: ${error instanceof Error ? error.message : String(error)}`;
        list.record({ name, passed: false, detail, picture: 'did-not-load.png' });
        return null;
    }
    opened.push(player);
    const seconds = (Date.now() - started) / 1000;
    await check(player, name, async () => { await player.checkStatus('loading'); return `ready in ${seconds.toFixed(0)} s`; });
    return player;
}

async function play(address: string): Promise<void> {
    const profile = options.profile === undefined ? mkdtempSync(path.join(tmpdir(), 'playtest-profile-')) : path.resolve(options.profile);
    const player = await visit(address, profile, options.profile === undefined ? 'first visit' : 'visit with the kept profile');
    if (player === null) return;
    let machine: Buffer = Buffer.alloc(0);
    if (options.profile !== undefined) {
        await check(player, 'Shift+Reload', async () => {
            try { await player.hardReload(); return 'ready again'; }
            catch {
                await player.shot('shift-reload-failed');
                await player.reload();
                throw new Error('The game did not start after Shift+Reload; an ordinary reload then started it.');
            }
        });
    }
    // The page opens in the first lesson, or for a returning player where he left it.
    await check(player, 'open the Free workshop', async () => {
        await player.chooseLevel('Free workshop');
        // The page kept a returning player's last machine on the bench.
        if (options.profile !== undefined) await player.menuTop(MenuButton.StartAgain);
        return 'opened';
    });
    if (!options.smoke) {
        await check(player, 'palette', async () => {
            const missing = await player.missingFromPalette();
            expect(missing.length === 0, `Not found in the palette: ${missing.join(', ')}`);
            return `all ${parts.length} shipped parts are offered`;
        });
    }
    let lamp: Placed = player.existing('lamp', 0, 1);
    await check(player, 'build a machine', async () => { lamp = await buildSignalMachine(player); return 'placed and connected'; });
    await check(player, 'run and reset', () => runSignalMachine(player, lamp));
    if (!options.smoke) {
        await check(player, 'save, reload, load', async () => {
            await player.menuTop(MenuButton.ResetCamera);
            const built = await player.look();
            machine = built;
            const saved = await player.menuTop(MenuButton.Save);
            expect(/saved/iu.test(saved), `Save said: ${saved}`);
            await player.reload();
            await loadSaved(player, built);
            return 'the saved machine came back';
        });
        await check(player, 'the loaded machine runs', () => runSignalMachine(player, lamp));
        await check(player, 'edits', async () => {
            const before = await player.look();
            let ramp = await player.place('ramp', 3, 5);
            await player.turn(ramp, Axis.Z, 15);
            ramp = await player.pull(await player.pull(ramp, Axis.X, 4), Axis.Y, 3);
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
    for (const id of options.part) {
        await check(player, `part ${id}`, async () => {
            const empty = await player.look();
            // Clear of the machine at -3 to 0, from which the game would push it aside.
            const placed = await player.place(id, -6, 3);
            await player.key('Escape');
            const built = await player.look();
            expect(await player.difference(empty, built) > 0, 'Nothing appeared on the bench.');
            await player.run();
            for (const moment of [1, 2, 3]) { await player.wait(500); await player.shot(`part-${id}-${moment}`); }
            await player.checkRun(`running ${id}`);
            await player.reset();
            await player.key('Escape');
            const left = await player.difference(built, await player.look());
            expect(left < 0.002, `Reset left ${(left * 100).toFixed(2)}% of the picture changed.`);
            await player.remove(placed);
            return 'placed, ran, reset and removed; judge its motion from the pictures';
        });
    }
    for (const part of toFilm) {
        await check(player, `film ${part.name}`, async () => {
            const film = await filmPart(player, part, made => { films.push(made); });
            return `${filmWords(film.setUp, film.changed)}; ${film.clip}, ${film.seconds.toFixed(1)} s`;
        });
    }
    if (options.smoke) await check(player, 'open a lesson', async () => { await player.chooseLevel('First principles'); return 'opened'; });
    else {
        for (const title of lessonTitles) await check(player, `open ${title}`, async () => { await player.chooseLevel(title); return 'opened'; });
        for (const title of Object.keys(solutions)) await check(player, `solve ${title}`, () => solve(player, title));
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

/** The clips as a table of the report; nothing when none was asked for. */
function filmTable(): readonly string[] {
    if (toFilm.length === 0) return [];
    return [
        '## Clips', '', 'The last column is a measurement, not a verdict: how much of the picture of the bench, everything on it included, a falling ball too, differed at most from the start of the Run.', '',
        '| Part | Set-up | Clip | Length | Still | Bench picture changed |', '| --- | --- | --- | --- | --- | --- |',
        ...films.map(film => `| ${film.part.name} | ${film.setUp.words} | [${film.clip}](${film.clip}) | ${film.seconds.toFixed(1)} s | [${film.still}](${film.still}) | ${(film.changed * 100).toFixed(2)}% |`), '',
    ];
}

const served = options.url === undefined ? await serve(options.bundle ?? publish()) : null;
const address = options.url ?? served?.url ?? '';
try { await play(address); }
catch (error) {
    // The game could not be played on from here; the report keeps what was found before.
    const detail = error instanceof Error ? error.message : String(error);
    list.record({ name: 'play on to the end', passed: false, detail, picture: '' });
} finally {
    for (const player of opened) await player.close(); if (served?.server.pid !== undefined) process.kill(-served.server.pid); }
// What the pages wrote until their browser closed counts too.
list.finish(opened);
const { checks } = list, failed = checks.filter(entry => !entry.passed);
writeFileSync(path.join(output, 'report.md'), [
    `# Playtest: ${failed.length === 0 ? 'passed' : `${failed.length} of ${checks.length} checks failed`}`, '',
    `Address: ${address}`, '', `${expected}.`, '', '| Check | Result | What happened | Picture |', '| --- | --- | --- | --- |',
    ...checks.map(entry => `| ${entry.name} | ${entry.passed ? 'pass' : 'FAIL'} | ${entry.detail.replaceAll('|', '/').replaceAll('\n', ' ')} | ${entry.picture} |`), '', ...filmTable(),
].join('\n'));
console.log(`${checks.length - failed.length} of ${checks.length} checks passed. Report: ${path.join(output, 'report.md')}`);
process.exitCode = failed.length === 0 ? 0 : 1;
