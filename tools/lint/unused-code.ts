// Runs knip over the TypeScript of the current folder and passes its JSON on: unused files, exports, types and packages, and missing ones.
// The arguments are the programs that the code checks start by name, so that their packages count as used.
import { spawnSync } from 'node:child_process';
import { cpSync, mkdtempSync, readFileSync, realpathSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { sourceFiles } from './source-files.ts';

/**
 * knip runs in a copy without build output: beside a built .js it reads that file and takes the .ts for unused. It leaves out an import of
 * a generated file that is not there when a .gitignore names that file.
 */
function copySources(folder: string) {
    const files = sourceFiles(process.cwd(), process.env).filter(file => /\.(ts|json|gitignore)$/.test(file));
    // knip itself finds nothing wrong with an empty folder.
    if (!files.some(file => file.endsWith('.ts'))) throw new Error('No TypeScript file was found.');
    for (const file of files) cpSync(file, join(folder, file));
    symlinkSync(resolve('node_modules'), join(folder, 'node_modules'));
}

/** knip reads the scripts of package.json, and finds the package of each program that they start. */
function nameTools(file: string, programs: readonly string[]) {
    const { scripts, ...project }: { scripts?: object } = JSON.parse(readFileSync(file, 'utf8'));
    writeFileSync(file, JSON.stringify({ ...project, scripts: { ...scripts, 'code-checks': programs.join(' && ') } }));
}

function main(programs: readonly string[]) {
    const folder = realpathSync(mkdtempSync(join(tmpdir(), 'unused-code-')));
    try {
        copySources(folder);
        nameTools(join(folder, 'package.json'), programs);
        const { status, error } = spawnSync(resolve('node_modules/.bin/knip'),
            ['--config', fileURLToPath(new URL('knip.jsonc', import.meta.url)), '--reporter', 'json', '--no-progress', '--no-config-hints'],
            { cwd: folder, stdio: ['ignore', 'inherit', 'inherit'] });
        if (error) throw error;
        process.exitCode = status ?? 2;
    } finally { rmSync(folder, { recursive: true }); }
}

main(process.argv.slice(2));
