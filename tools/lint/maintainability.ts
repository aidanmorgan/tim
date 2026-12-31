// Fails when a TypeScript function has a maintainability index under 25, the limit that the C# gate uses (0 to 100, higher is better).
// The lines and branches of a nested function also count towards the function around it. Tests are not measured.
import { execFileSync } from 'node:child_process';
import { mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { analyseFile, DEFAULT_THRESHOLDS } from 'code-multivitals';

const LOWEST_INDEX = 25;

/** Every function of a file under the limit. A file that cannot be read or parsed is a failure too: the package reports it as a file without functions. */
function findings(file: string) {
    const { functions, parseError } = analyseFile(file, DEFAULT_THRESHOLDS);
    if (parseError) return [`${file}: not measured: ${parseError}`];
    return functions.filter(measured => !(measured.maintainabilityIndex >= LOWEST_INDEX))
        .map(measured => `${file}:${measured.startLine}: ${measured.name} has a maintainability index of ${measured.maintainabilityIndex}. The lowest allowed is ${LOWEST_INDEX}.`);
}

/** The check must report a long function and a file that does not parse, and must leave a short function alone. */
function checkItself() {
    const folder = mkdtempSync(join(tmpdir(), 'maintainability-'));
    try {
        const planted = join(folder, 'planted.ts'), broken = join(folder, 'broken.ts');
        const lines = Array.from({ length: 300 }, (_, line) => `    total += values[${line}] * ${line};`).join('\n');
        writeFileSync(planted, `function short(a: number) { return a; }\nfunction long(values: number[]) {\n    let total = 0;\n${lines}\n    return total;\n}\n`);
        writeFileSync(broken, 'function broken( {');
        const reported = findings(planted);
        if (reported.length !== 1 || !reported[0].includes(': long has')) throw new Error(`Only the long function must be reported, not: ${reported.join('; ')}`);
        if (findings(broken).length !== 1) throw new Error('A file that does not parse must be reported.');
    } finally { rmSync(folder, { recursive: true }); }
}

checkItself();
const files = execFileSync('git', ['ls-files', '--cached', '--others', '--exclude-standard', '--deduplicate', '--', '*.ts', ':(exclude)*.test.ts', ':(exclude)_bmad', ':(exclude)_bmad-output'],
    { encoding: 'utf8' }).split('\n').filter(Boolean);
if (files.length === 0) throw new Error('No TypeScript file was found.');
const reported = files.flatMap(findings);
for (const finding of reported) console.error(finding);
console.log(`Maintainability of ${files.length} TypeScript files: ${reported.length} under the limit of ${LOWEST_INDEX}.`);
process.exitCode = reported.length === 0 ? 0 : 1;
