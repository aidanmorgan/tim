// Fails when a TypeScript function has a maintainability index under 25, the limit that the C# gate uses (0 to 100, higher is better).
// The lines and branches of a nested function also count towards the function around it. Tests are not measured.
import { globSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { analyseFile, DEFAULT_THRESHOLDS } from 'code-multivitals';

const LOWEST_INDEX = 25;

/** Every function of a file under the limit. A file that cannot be read or parsed is a failure too: the package reports it as a file without functions. */
function findings(file: string): string[] {
    const { functions, parseError } = analyseFile(file, DEFAULT_THRESHOLDS);
    if (parseError) return [`${file}: not measured: ${parseError}`];
    return functions.filter(measured => !(measured.maintainabilityIndex >= LOWEST_INDEX))
        .map(measured => `${file}:${measured.startLine}: ${measured.name} has a maintainability index of ${measured.maintainabilityIndex}. The lowest allowed is ${LOWEST_INDEX}.`);
}

/** A function that adds up the given number of terms, one on each line. */
function sumOf(name: string, terms: number): string {
    const lines = Array.from({ length: terms }, (_, term) => `    total += values[${term}] * ${term};`).join('\n');
    return `function ${name}(values: number[]) {\n    let total = 0;\n${lines}\n    return total;\n}\n`;
}

/** The check must report a function just under the limit (24.9) and a file that does not parse, and must leave a function at the limit alone. */
function checkItself(): void {
    const folder = mkdtempSync(path.join(tmpdir(), 'maintainability-'));
    try {
        const planted = path.join(folder, 'planted.ts'), broken = path.join(folder, 'broken.ts');
        writeFileSync(planted, sumOf('within', 149) + sumOf('under', 150));
        writeFileSync(broken, 'function broken( {');
        const reported = findings(planted);
        if (reported.length !== 1 || !reported[0].includes(': under has')) throw new Error(`Only the function under the limit must be reported, not: ${reported.join('; ')}`);
        if (findings(broken).length !== 1) throw new Error('A file that does not parse must be reported.');
    } finally { rmSync(folder, { recursive: true }); }
}

checkItself();
// Not listed with Git: the pre-commit hook runs this in a copy of the tree that is not a repository.
const files = globSync('**/*.{ts,mts,cts}', { exclude: ['**/.*', '**/node_modules', '**/bin', '**/obj', '**/build', '**/AppBundle', '**/TestResults', '**/plans', '_bmad', '_bmad-output', '**/*.test.{ts,mts,cts}'] }).toSorted();
if (files.length === 0) throw new Error('No TypeScript file was found.');
const reported = files.flatMap(file => findings(file));
for (const finding of reported) console.error(finding);
console.log(`Maintainability of ${files.length} TypeScript files: ${reported.length} under the limit of ${LOWEST_INDEX}.`);
process.exitCode = reported.length === 0 ? 0 : 1;
