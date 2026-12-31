// Starts a function of check-tools.ts. Node runs no TypeScript file with an enum, so this compiles that file first. Whatever goes wrong here
// ends with 2, the exit code for a check that did not run properly.
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';

type Tools = typeof import('./check-tools.ts');
type Command = (interrupted: AbortSignal) => Promise<void>;

async function compileAndRun(choose: (tools: Tools) => Command, interrupted: AbortSignal) {
    const folder = mkdtempSync(join(tmpdir(), 'check-tools-'));
    try {
        const { default: ts } = await import('typescript');
        const compiled = join(folder, 'check-tools.mjs');
        const compilerOptions = { target: ts.ScriptTarget.ES2024, module: ts.ModuleKind.ESNext };
        writeFileSync(compiled, ts.transpileModule(readFileSync(new URL('check-tools.ts', import.meta.url), 'utf8'), { compilerOptions }).outputText);
        const tools: Tools = await import(pathToFileURL(compiled).href);
        await choose(tools)(interrupted);
    } finally { rmSync(folder, { recursive: true }); }
}

/** An interrupted command ends its tools and removes its files before it ends itself. */
export async function start(name: string, choose: (tools: Tools) => Command) {
    const interruption = new AbortController();
    const interrupt = (signal: NodeJS.Signals) => { interruption.abort(new Error(`It was interrupted by ${signal}.`)); };
    process.on('SIGINT', interrupt);
    process.on('SIGTERM', interrupt);
    process.on('SIGHUP', interrupt);
    try { await compileAndRun(choose, interruption.signal); } catch (error) {
        console.log(JSON.stringify({ ok: false, faults: [{ tool: name, reason: String(error) }] }));
        process.exitCode = 2;
    }
}
