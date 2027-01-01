// Runs knip over the TypeScript of the current folder and passes its JSON on: unused files, exports, types and packages, and missing ones.
// The arguments are the programs that the code checks start by name, so that their packages count as used.
import { spawnSync } from 'node:child_process';
import { cpSync, existsSync, mkdtempSync, readFileSync, realpathSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { sourceFiles } from './source-files.ts';

/**
 * The keys of package.json that hide unused code from knip: its own configuration, files that count as started, and packages that are never
 * reported as unused. They are names of an external format, and no enum, because Node starts this file as it is and runs no enum.
 */
const HIDING_KEYS: ReadonlySet<string> = new Set(['knip', 'main', 'module', 'browser', 'bin', 'exports', 'types', 'typings', 'typesVersions',
    'publishConfig', 'workspaces', 'peerDependencies', 'optionalDependencies']);

/**
 * knip runs in a copy without build output: beside a built .js it reads that file and takes the .ts for unused. It leaves out an import of
 * a generated file that is not there when a .gitignore names that file.
 */
function copySources(folder: string): void {
    const files = sourceFiles(process.cwd(), process.env).filter(file => /\.(?:[cm]?ts|json|gitignore)$/u.test(file));
    // knip itself finds nothing wrong with an empty folder.
    if (!files.some(file => file.endsWith('ts'))) throw new Error('No TypeScript file was found.');
    for (const file of files) cpSync(file, path.join(folder, file));
    symlinkSync(path.resolve('node_modules'), path.join(folder, 'node_modules'));
}

/**
 * knip reads the scripts of package.json, and finds the package of each program that they start. The programs go into a second "scripts" at
 * the end, which replaces the first, so that every line keeps its number for the findings.
 */
function nameTools(file: string, programs: readonly string[]): void {
    const text = readFileSync(file, 'utf8');
    const project: unknown = JSON.parse(text);
    if (typeof project !== 'object' || project === null) throw new Error('package.json holds no object.');
    const hiding = Object.keys(project).find(key => HIDING_KEYS.has(key));
    if (hiding) throw new Error(`package.json must not have '${hiding}': it hides unused code. Configure knip in tools/lint/knip.jsonc.`);
    const own = 'scripts' in project && typeof project.scripts === 'object' ? project.scripts : {};
    const scripts = JSON.stringify({ ...own, 'code-checks': programs.join(' && ') });
    writeFileSync(file, `${text.slice(0, text.lastIndexOf('}'))}, "scripts": ${scripts}}`);
}

function main(programs: readonly string[]): void {
    const folder = realpathSync(mkdtempSync(path.join(tmpdir(), 'unused-code-')));
    try {
        copySources(folder);
        nameTools(path.join(folder, 'package.json'), programs);
        // Only the second reporter names a pattern of the configuration that matches no file.
        const symbols = path.join(folder, 'symbols.txt');
        const { status, error } = spawnSync(path.resolve('node_modules/.bin/knip'),
            ['--config', path.resolve('tools/lint/knip.jsonc'), '--no-progress', '--no-suppressions', '--treat-config-hints-as-errors',
                '--reporter', 'json', '--reporter', 'symbols', '--output-file', `symbols=${symbols}`],
            { cwd: folder, stdio: ['ignore', 'inherit', 'inherit'] });
        if (error) throw error;
        if (status !== 0 && existsSync(symbols)) process.stderr.write(readFileSync(symbols));
        process.exitCode = status ?? 2;
    } catch (error) {
        // The check shows the start of this text. An uncaught error would begin with a piece of this file.
        console.error(error instanceof Error ? error.message : error);
        process.exitCode = 2;
    } finally { rmSync(folder, { recursive: true }); }
}

main(process.argv.slice(2));
