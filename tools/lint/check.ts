// The one code check: npm run lint:check. Node runs no TypeScript file with an enum, so this compiles check-tools.ts, which holds the
// tools, and runs it. Whatever goes wrong here ends with 2, the exit code for a check that did not run properly.
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';

async function main() {
    const folder = mkdtempSync(join(tmpdir(), 'check-tools-'));
    try {
        const { default: ts } = await import('typescript');
        const compiled = join(folder, 'check-tools.mjs');
        const compilerOptions = { target: ts.ScriptTarget.ES2024, module: ts.ModuleKind.ESNext };
        writeFileSync(compiled, ts.transpileModule(readFileSync(new URL('check-tools.ts', import.meta.url), 'utf8'), { compilerOptions }).outputText);
        await import(pathToFileURL(compiled).href);
    } catch (error) {
        console.log(JSON.stringify({ ok: false, faults: [{ tool: 'check', reason: String(error) }] }));
        process.exitCode = 2;
    } finally { rmSync(folder, { recursive: true }); }
}

await main();
