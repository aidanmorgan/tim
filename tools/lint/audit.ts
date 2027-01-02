// Asks npm and NuGet which packages have a known fault. Only GitHub runs this, because it needs the network. It reports and stops nothing: the
// complete answers go into a file, and one line says what was found and where that file is. The line is a warning on the run when something
// was found, and also when an audit could not run.
// node tools/lint/audit.ts <file for the complete report> <where a person finds that file after the run> [<milliseconds for each audit>]
import { spawnSync } from 'node:child_process';
import { writeFileSync } from 'node:fs';

/** What a command said. */
interface Answer { readonly exitCode: number | null; readonly output: string; readonly errors: string }
/** How many faults of each severity were found. The names of the severities are the auditor's own. */
type Counts = ReadonlyMap<string, number>;
interface Result { readonly text: string; readonly isWarning: boolean; readonly report: string }
/** 'count' throws when the answer holds no result. */
interface Auditor { readonly name: string; readonly program: string; readonly options: readonly string[]; readonly count: (answer: Answer) => Counts }

const field = (value: unknown, name: string): unknown => (typeof value === 'object' && value !== null ? Reflect.get(value, name) : undefined);
const list = (value: unknown): unknown[] => (Array.isArray(value) ? value : []);
const textIn = (value: unknown, name: string, otherwise: string): string => {
    const found = field(value, name);
    return typeof found === 'string' && found !== '' ? found : otherwise;
};
const firstLine =(text: string): string | undefined => text.split('\n').find(line => line.trim() !== '')?.trim();
const messageOf = (error: unknown): string => (error instanceof Error ? error.message : String(error));

/** npm ends with 1 when it finds something and also when it cannot reach the registry. Only an audit that ran has counts. */
function countNpm({ output, errors }: Answer): Counts {
    if (!output.trimStart().startsWith('{')) throw new Error(firstLine(errors) ?? firstLine(output) ?? 'npm said nothing.');
    const report: unknown = JSON.parse(output);
    const counts = field(field(report, 'metadata'), 'vulnerabilities');
    if (typeof counts !== 'object' || counts === null) throw new Error(firstLine(textIn(report, 'message', 'npm gave no counts.')));
    return new Map(Object.entries(counts).filter(([severity]) => severity !== 'total').map(([severity, count]) => [severity, Number(count)]));
}

/** .NET lists a package again for each project that uses it. A fault counts once for each version of a package. */
function countNuGet({ exitCode, output, errors }: Answer): Counts {
    if (exitCode !== 0) throw new Error(firstLine(errors) ?? firstLine(output) ?? `dotnet ended with ${exitCode}.`);
    const report: unknown = JSON.parse(output);
    const [problem] = list(field(report, 'problems'));
    if (problem !== undefined) throw new Error(firstLine(textIn(problem, 'text', 'dotnet named a problem without a text.')));
    const projects = list(field(report, 'projects'));
    if (projects.length === 0) throw new Error('dotnet named no project.');
    const packages = projects.flatMap(project => list(field(project, 'frameworks')))
        .flatMap(framework => ['topLevelPackages', 'transitivePackages'].flatMap(kind => list(field(framework, kind))));
    const faults = new Map(packages.flatMap(used => list(field(used, 'vulnerabilities')).map(fault => [
        [field(used, 'id'), field(used, 'resolvedVersion'), field(fault, 'advisoryurl')].join(' '), textIn(fault, 'severity', 'unknown').toLowerCase(),
    ])));
    const counts = new Map<string, number>();
    for (const severity of faults.values()) counts.set(severity, (counts.get(severity) ?? 0) + 1);
    return counts;
}

const AUDITORS: readonly Auditor[] = [
    { name: 'npm', program: 'npm', options: ['audit', '--json'], count: countNpm },
    {
        name: 'NuGet', program: 'dotnet', count: countNuGet,
        options: ['package', 'list', '--project', 'CuriousContraptions.slnx', '--vulnerable', '--include-transitive', '--format', 'json', '--no-restore'],
    },
];

/** A registry can take the call and then say nothing, so an audit that gives no answer in time is ended, and did not run. */
function audit({ name, program, options, count }: Auditor, timeout: number): Result {
    const run = spawnSync(program, options, { encoding: 'utf8', maxBuffer: Infinity, timeout, killSignal: 'SIGKILL' });
    const { status, stdout, stderr } = run;
    const report = `$ ${program} ${options.join(' ')}\nexit code: ${status}\n${stdout}${stderr}\n`;
    try {
        if (run.error) throw run.error;
        const found = [...count({ exitCode: status, output: stdout, errors: stderr })].filter(([, number]) => number !== 0);
        const text = found.length === 0 ? 'no known fault' : found.map(([severity, number]) => `${number} ${severity}`).join(', ');
        return { text: `${name}: ${text}`, isWarning: found.length > 0, report };
    } catch (error) {
        return { text: `${name}: the audit did not run (${messageOf(error)})`, isWarning: true, report: `${report}${messageOf(error)}\n` };
    }
}

/** A report that cannot be written is a part of the one line too. */
function keep(file: string, place: string, results: readonly Result[]): Result {
    try {
        writeFileSync(file, results.map(result => result.report).join('\n'));
        return { text: `Complete report: ${place}`, isWarning: false, report: '' };
    } catch (error) { return { text: `The complete report could not be written (${messageOf(error)})`, isWarning: true, report: '' }; }
}

function main(file: string, place: string, timeout: number): void {
    const results = AUDITORS.map(auditor => audit(auditor, timeout));
    const parts = [...results, keep(file, place, results)];
    const line = `Known faults in packages. ${parts.map(part => part.text).join('. ')}`;
    // GitHub reads a warning from a line of this form, where % starts an escape.
    console.log(parts.some(part => part.isWarning) ? `::warning title=Package audit::${line.replaceAll('%', '%25')}` : line);
}

const [file = '', place = file, timeout = '120000'] = process.argv.slice(2);
main(file, place, Number(timeout));
