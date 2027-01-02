// The tools of the one code check, and the list of similar code for a review. start.ts compiles and runs this file.
// The quick tools run all at once, in the current folder. With --commit <repository> --for <process>, the C# steps follow, and then the typed
// steps, which read TypeScript that the C# builds write: the current folder is then a copy of what that process is about to commit to that
// repository. One such check runs at a time. With --built, only
// the typed steps run, in a folder that is built: GitHub runs the quick tools before its builds. The one line of JSON says what was found,
// and names a tool's complete output only where that tool found something. It also names what did not run.
import { execFileSync, spawn, spawnSync } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import { once } from 'node:events';
import { closeSync, ftruncateSync, mkdirSync, mkdtempSync, openSync, readFileSync, readdirSync, realpathSync, rmSync, writeFileSync, writeSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { parseArgs } from 'node:util';
import { gunzipSync } from 'node:zlib';

/** The findings printed for one tool; its raw file has them all. */
const MOST_FINDINGS = 10;
const LONGEST_MESSAGE = 240;
const LOCKF = '/usr/bin/lockf';
/** The exit code of lockf when somebody else has the lock (EX_TEMPFAIL). */
const LOCK_IS_TAKEN = 75;
/** The exit code of lockf -n when there is no such file (EX_UNAVAILABLE). */
const LOCK_FILE_IS_GONE = 69;

enum Tool {
    Suppressions = 'suppressions',
    RuleTests = 'ast-grep-tests',
    AstGrep = 'ast-grep',
    LintCanary = 'lint-canary',
    Oxlint = 'oxlint',
    TypeScript = 'tsc',
    StrictTypes = 'strict-types',
    Maintainability = 'maintainability',
    DependencyCruiser = 'dependency-cruiser',
    UnusedCode = 'knip',
    SimilarCode = 'jscpd',
    SolutionRestore = 'csharp-restore',
    SolutionBuild = 'csharp-solution',
    PlaytestBuild = 'csharp-playtest',
    WebRestore = 'csharp-web-restore',
    WebBuild = 'csharp-web',
    StagedTestsBuild = 'csharp-check-staged-tests',
    PolicyBuild = 'csharp-verify-policy',
    StagedTests = 'staged-tests',
    GateTests = 'csharp-gate-tests',
    ShippedTypes = 'tsc-shipped',
    BrowserTypes = 'tsc-e2e',
    TypedLint = 'oxlint-typed',
}

enum ExitCode { Clean = 0, Findings = 1, NotRunProperly = 2 }

/** A program that a signal ended has no exit code. */
interface Run { readonly exitCode: number | null; readonly signal: NodeJS.Signals | null; readonly stdout: string; readonly stderr: string }
interface Finding { readonly rule: string; readonly at: string; readonly message: string }
interface Check {
    readonly tool: Tool;
    readonly command: readonly string[];
    readonly environment?: Readonly<Record<string, string>>;
    /** The tool writes JSON itself. The text of any other tool is wrapped in JSON. */
    readonly json?: true;
    /** Reads the findings, and throws when the output is not what the tool writes. */
    readonly findings: (run: Run) => Finding[];
}
interface Result { readonly tool: Tool; readonly raw: string; readonly findings: readonly Finding[]; readonly fault?: string }
/** Where a check runs, and where its raw output goes. */
interface Place { readonly folder: string; readonly reports: string; readonly environment: NodeJS.ProcessEnv; readonly interrupted: AbortSignal }

function field(value: unknown, name: string): unknown {
    if (typeof value !== 'object' || value === null || !(name in value)) throw new Error(`Its JSON has no '${name}'.`);
    return Reflect.get(value, name);
}
function entries(value: unknown): [string, unknown][] {
    if (typeof value !== 'object' || value === null) throw new Error('Its JSON has another value where an object belongs.');
    return Object.entries(value);
}
function text(value: unknown): string {
    if (typeof value !== 'string') throw new TypeError('Its JSON has another value where a text belongs.');
    return value;
}
function count(value: unknown): number {
    if (typeof value !== 'number') throw new TypeError('Its JSON has another value where a number belongs.');
    return value;
}
function list(value: unknown): unknown[] {
    if (!Array.isArray(value)) throw new TypeError('Its JSON has another value where a list belongs.');
    return value;
}

/** A match of a pattern with named groups. A group that took no part is undefined, which the type of the language leaves out. */
interface Match { groups?: Partial<Record<string, string>> }

/** One finding for each match; the pattern names the groups place, line, rule and message, and may leave any out. */
const matches = (source: string, pattern: RegExp, rule: string, message = ''): Finding[] => [...source.matchAll(pattern)].map(({ groups = {} }: Match) => ({
    rule: groups['rule'] ?? rule,
    at: [groups['place'], groups['line']].filter(part => part !== undefined).join(':'),
    message: groups['message'] ?? message,
}));

/** The lines of tsc, the C# compiler and MSBuild. The place and the rule can be missing. */
const compilerErrors = (run: Run): Finding[] =>
    matches(run.stdout, /^\s*(?:(?<place>\S.*?)(?:\((?<line>\d+)[\d,-]*\))?\s*: )?error(?: (?<rule>\w+))?\s*: (?<message>.*?)(?: \[[^\]]+\])?$/gmu, 'build');

/** How .NET says that it cannot load the program it starts. MSBuild leaves these words out of its quiet output, and its binary log has them. */
const BROKEN_PROGRAM = ['TypeLoadException', 'BadImageFormatException', 'InvalidProgramException'].map(name => `Unhandled exception. System.${name}`);

/** On 1 January 2027 a compiler server wrote programs that cannot start. The build then reports hundreds of missing types, and no source is wrong. */
function buildErrors(run: Run, log: string): Finding[] {
    const ended = /\bexited with code 134\b/u.test(run.stdout) ? gunzipSync(readFileSync(log)) : undefined;
    if (ended !== undefined && BROKEN_PROGRAM.some(words => ended.includes(words))) {
        throw new Error(`The compiler wrote a broken program. No source is at fault. Log: ${log}`);
    }
    return compilerErrors(run);
}

const GATE_CLASSES = ['CuriousContraptions.Tests.CSharpStaticGateTests', 'CuriousContraptions.Tests.WorkshopUiFailureTests'];

enum TestEvent { ClassStarting = 1, TestStarting = 2, TestPassed = 3, TestFailed = 4, OtherFailure = 5, AssemblyFinished = 6 }

/** The lines of xUnit's JSON report that are read here. The other failures are of the program itself, and of the cleaning up after tests. */
const TEST_EVENTS: ReadonlyMap<string, TestEvent> = new Map([
    ['test-class-starting', TestEvent.ClassStarting],
    ['test-starting', TestEvent.TestStarting],
    ['test-passed', TestEvent.TestPassed],
    ['test-failed', TestEvent.TestFailed],
    ['error', TestEvent.OtherFailure],
    ...['test', 'test-case', 'test-method', 'test-class', 'test-collection', 'test-assembly'].map((cleaned): [string, TestEvent] =>
        [`${cleaned}-cleanup-failure`, TestEvent.OtherFailure]),
    ['test-assembly-finished', TestEvent.AssemblyFinished],
]);
interface ReportLine { readonly name: string; readonly event: TestEvent | undefined; readonly content: unknown }

const contentsOf = (lines: readonly ReportLine[], event: TestEvent): unknown[] => lines.filter(line => line.event === event).map(({ content }) => content);

/** Throws unless every gate test ran and was counted. The exit code does not say so: it is 0 for an empty run and for a skipped test. */
function requireCompleteRun(lines: readonly ReportLine[]): void {
    const having = (event: TestEvent): unknown[] => contentsOf(lines, event);
    const [result, ...others] = having(TestEvent.AssemblyFinished);
    if (result === undefined || others.length > 0) throw new Error('It did not finish its tests.');
    const counted = (name: string): number => count(field(result, name));
    const total = counted('TestsTotal'), failed = counted('TestsFailed'), skipped = counted('TestsSkipped'), notRun = counted('TestsNotRun');
    if (total === 0) throw new Error('It ran no test.');
    if (skipped > 0 || notRun > 0) throw new Error(`It skipped ${skipped} of its tests, and did not run ${notRun}.`);
    const classes = new Set(having(TestEvent.ClassStarting).map(started => text(field(started, 'TestClassName'))));
    const missing = GATE_CLASSES.filter(name => !classes.has(name));
    if (missing.length > 0) throw new Error(`It ran no test of ${missing.join(' and ')}.`);
    const seenFailed = having(TestEvent.TestFailed).length, seen = having(TestEvent.TestPassed).length + seenFailed;
    if (total !== seen || failed !== seenFailed) throw new Error(`It counted ${total} tests with ${failed} failed, and reported ${seen} with ${seenFailed} failed.`);
}

/** A failed test is one finding. A gate test that lists its violations, one in each line, gives a finding for each. */
function failureFindings(rule: string, message: string): Finding[] {
    const violations = /^\s*\d+ C# static gate violation\(s\):\n(?<lines>[^]+)$/u.exec(message)?.groups?.['lines'];
    return violations === undefined ? [{ rule, at: '', message }]
        : matches(violations, /^\s*(?:(?<place>[^\s:]+\.\w+(?::\d+)?):? )?(?<message>\S.*)$/gmu, rule);
}

function gateTestFindings(run: Run): Finding[] {
    const lines = [...run.stdout.matchAll(/^\{"\$type":"(?<name>[\w-]+)".*$/gmu)].map(({ 0: line, groups: { name = '' } = {} }): ReportLine =>
        ({ name, event: TEST_EVENTS.get(name), content: JSON.parse(line) }));
    requireCompleteRun(lines);
    const tests = new Map(contentsOf(lines, TestEvent.TestStarting).map(test => [field(test, 'TestUniqueID'), text(field(test, 'TestDisplayName'))]));
    return lines.flatMap(({ name, event, content }) => {
        const failed = event === TestEvent.TestFailed;
        if (!failed && event !== TestEvent.OtherFailure) return [];
        const test = failed ? tests.get(field(content, 'TestUniqueID')) : undefined;
        return failureFindings(test ?? name, list(field(content, 'Messages')).map(message => text(message)).join('\n'));
    });
}

/** Without the TypeScript that the builds write, half of the types are unknown, and the findings say nothing about the code. */
function typeFindings(run: Run): Finding[] {
    const found = compilerErrors(run);
    if (found.some(({ rule, message }) => rule === 'TS2307' && /\/\.(?:wire|enums)\//u.test(message))) {
        throw new Error('Generated TypeScript is missing. Build CuriousContraptions.Abstractions first.');
    }
    return found;
}

/** The search prints the place and the text it refuses: a tag that hides an export, or a comment that switches a rule off. */
const suppressionFindings = (run: Run): Finding[] =>
    [...run.stdout.matchAll(/^(?<place>[^:\n]+:\d+):(?:\W?(?<tag>@\w+))?/gmu)].map(({ groups = {} }) => ({
        rule: 'no-suppressions',
        at: groups['place'] ?? '',
        message: groups['tag'] ? `${groups['tag']} hides an unused export from the unused-code check. Remove the tag, and the export if nothing uses it.`
            : 'A comment must not switch a lint rule off. Fix the code.',
    }));

/** Our own scripts end with a line that counts the findings. Without it, or with another number, the script broke off. */
function countedFindings(run: Run, rule: string): Finding[] {
    const found = matches(run.stderr, /^(?<place>[^\n:]+)(?::(?<line>\d+))?: (?<message>.+)$/gmu, rule);
    const counted = /\b(?<number>\d+) (?:findings|under the limit)/u.exec(run.stdout)?.groups?.['number'];
    if (counted !== String(found.length)) throw new Error(`It counted ${counted ?? 'no'} findings, and ${found.length} can be read.`);
    return found;
}

/** Every rule of oxlint has a code. A diagnostic without one says that the file is no valid TypeScript. */
const oxlintRule = (found: unknown): string => (typeof found === 'object' && found !== null && 'code' in found ? text(found.code) : 'parse-error');

function oxlintFindings(run: Run): Finding[] {
    const output: unknown = JSON.parse(run.stdout);
    if (count(field(output, 'number_of_files')) === 0) throw new Error('It checked no file.');
    return list(field(output, 'diagnostics')).map(found => {
        const lines = list(field(found, 'labels')).map(label => count(field(field(label, 'span'), 'line')));
        return { rule: oxlintRule(found), at: [text(field(found, 'filename')), ...lines.slice(0, 1)].join(':'), message: text(field(found, 'message')) };
    });
}

const astGrepFindings = (run: Run): Finding[] => list(JSON.parse(run.stdout)).map(found => ({
    rule: text(field(found, 'ruleId')),
    at: `${text(field(found, 'file'))}:${count(field(field(field(found, 'range'), 'start'), 'line')) + 1}`,
    message: text(field(found, 'message')),
}));

function cruiserFindings(run: Run): Finding[] {
    const summary = field(JSON.parse(run.stdout), 'summary');
    if (count(field(summary, 'totalCruised')) === 0) throw new Error('It checked no file.');
    return list(field(summary, 'violations')).map(found => ({
        rule: text(field(field(found, 'rule'), 'name')), at: text(field(found, 'from')), message: `Forbidden import of ${text(field(found, 'to'))}.`,
    }));
}

/** What to do about each kind of issue that knip gives; its name says which kind it is. */
const KNIP_ADVICE: ReadonlyMap<string, string> = new Map([
    ['files', 'Nothing uses this file. Remove it, or name what starts it in tools/lint/knip.jsonc.'],
    ['dependencies', 'Nothing uses this package. Remove it from package.json.'],
    ['devDependencies', 'Nothing uses this package. Remove it from package.json.'],
    ['unlisted', 'package.json does not list this package.'],
    ['binaries', 'No package in package.json has this program.'],
    ['unresolved', 'This import leads to no file.'],
]);

/** One row of the report holds a file and, for each kind of issue, a list. */
const knipFindings = (run: Run): Finding[] => list(field(JSON.parse(run.stdout), 'issues')).flatMap(row => {
    const file = text(field(row, 'file'));
    return entries(row).filter(([kind]) => kind !== 'file').flatMap(([kind, found]) => list(found).map(issue => ({
        rule: kind,
        at: typeof issue === 'object' && issue !== null && 'line' in issue ? `${file}:${count(issue.line)}` : file,
        message: `${text(field(issue, 'name'))}: ${KNIP_ADVICE.get(kind) ?? 'Nothing outside this file uses it. Remove it, or only its export.'}`,
    })));
});

/** The files that are not staged, and the staged tests that are skipped. The tool scans copies: "Anvil snapshot 0.ts: Part.cs". */
function stagedTestFindings(run: Run): Finding[] {
    const names = new Map([...run.stdout.matchAll(/^Anvil snapshot (?<copy>\d+\.ts): (?<name>.+)$/gmu)]
        .map(({ groups = {} }: Match) => [groups['copy'], groups['name']]));
    const unstaged = /^Not staged:\n(?<files>[^]*?)^End of the list\.$/mu.exec(run.stderr)?.groups?.['files'] ?? '';
    return [
        ...matches(unstaged, /^ {2}(?<place>.+)$/gmu, 'staged-source', 'The commit would not hold this C# file. Stage it, or move it outside the repository.'),
        ...matches(run.stdout, /"title": "(?<message>[^"\n]+)",\n\s*"message": "[^\n]+",\n\s*"file": "(?<place>[^"\n]+)",\n\s*"line": (?<line>\d+)/gu, 'TEST-001')
            .map(({ rule, at, message }) => ({ rule, message, at: at.replace(/^\d+\.ts/u, copy => names.get(copy) ?? copy) })),
    ];
}

/** Everything in the tree that needs no build, except knip. A tool joins with one entry. */
const TOOLS: readonly Check[] = [
    { tool: Tool.Suppressions, command: ['tools/lint/no-suppressions.sh'], findings: suppressionFindings },
    { tool: Tool.RuleTests, command: ['ast-grep', 'test', '--skip-snapshot-tests'],
        findings: run => matches(run.stdout, /^FAIL (?<rule>\S+)/gmu, 'rule-tests', 'This lint rule fails its own cases in tools/lint/tests.') },
    { tool: Tool.AstGrep, command: ['ast-grep', 'scan', '--json=compact', '--globs', '!**/node_modules/**'], json: true, findings: astGrepFindings },
    { tool: Tool.LintCanary, command: ['tools/lint/lint-canary.sh'],
        findings: run => matches(run.stderr, /^error: (?<message>.+)$/gmu, 'lint-canary') },
    { tool: Tool.Oxlint, command: ['oxlint', '-c', '.oxlintrc.json', '-f', 'json'], json: true, findings: oxlintFindings },
    { tool: Tool.TypeScript, command: ['tsc', '-p', 'tools/lint', '--pretty', 'false'], findings: compilerErrors },
    { tool: Tool.StrictTypes, command: ['node', 'tools/lint/strict-types.ts'], findings: run => countedFindings(run, 'strict-types') },
    { tool: Tool.Maintainability, command: ['node', 'tools/lint/maintainability.ts'], findings: run => countedFindings(run, 'maintainability-index') },
    { tool: Tool.DependencyCruiser, command: ['depcruise', '--config', 'tools/lint/dependency-cruiser.json', '-T', 'json', '.'], json: true, findings: cruiserFindings },
];

/** It learns the programs of the other tools, whose packages no TypeScript file imports. */
const QUICK: readonly Check[] = [...TOOLS, { tool: Tool.UnusedCode, json: true, findings: knipFindings,
    command: ['node', 'tools/lint/unused-code.ts', ...new Set([...TOOLS.map(({ command: [program = ''] }) => program), 'jscpd', 'tsgolint'])] }];

/** In order: oxlint starts tsgolint, which does not say that an import leads nowhere, and the compiler does. */
const TYPED: readonly Check[] = [
    { tool: Tool.ShippedTypes, command: ['tsc', '-p', 'tsconfig.shipped.json', '--pretty', 'false'], findings: typeFindings },
    { tool: Tool.BrowserTypes, command: ['tsc', '-p', 'tools/e2e', '--pretty', 'false'], findings: typeFindings },
    { tool: Tool.TypedLint, command: ['oxlint', '--type-aware', '-c', '.oxlintrc.typed.json', '-f', 'json'], json: true, findings: oxlintFindings },
];
const TYPED_NAMES = TYPED.map(({ tool }) => tool).join(', ');

/**
 * The C# static gate (Story 9R.0), in order: each step needs the ones before it. Everything is built from scratch, so no stale output
 * hides a warning, without response files, so none adds a switch, and with a binary log. The gate tests read from those logs what each
 * compiler run received.
 */
function csharpChecks(snapshot: string, repository: string, logs: string): Check[] {
    const solution = path.join(snapshot, 'CuriousContraptions.slnx');
    const web = path.join(snapshot, 'CuriousContraptions.web/CuriousContraptions.web.csproj');
    // One project at a time: a fresh tree restored in parallel races on shared obj/ files.
    const restore = (tool: Tool, project: string): Check => ({ tool, findings: compilerErrors,
        command: ['dotnet', 'restore', project, '-nologo', '-v', 'q', '--disable-parallel', '-noAutoResponse'] });
    const build = (tool: Tool, log: string, project: string, ...properties: string[]): Check => ({ tool, findings: run => buildErrors(run, `${logs}/${log}.binlog`),
        command: ['dotnet', 'build', project, ...properties, '-nologo', '-v', 'q', '--no-restore', '--no-incremental', '-noAutoResponse', `-bl:${logs}/${log}.binlog`] });
    // A file-based app refuses the switches that only MSBuild has.
    const app = (tool: Tool, log: string, file: string): Check => ({ tool, findings: compilerErrors,
        command: ['dotnet', 'build', path.join(snapshot, 'tools/anvil', file), '-nologo', '-v', 'q', `-bl:${logs}/${log}.binlog`] });
    return [
        restore(Tool.SolutionRestore, solution),
        // Godot's import makes the files that the Workshop's tests load. The gate tests start no Workshop, and Godot can crash on sound code.
        build(Tool.SolutionBuild, 'solution', solution, '-p:TwoDogAutoImport=false'),
        // The projects that the browser preview compiles with other switches, against the references that the solution build has just made.
        build(Tool.PlaytestBuild, 'playtest', path.join(snapshot, 'CuriousContraptions.Playtest.slnf'), '--no-dependencies', '-p:PlaytestDiagnostics=true'),
        // The solution leaves the web host's browser build to the publish. This compiles its sources, without an app bundle, an import or the
        // export of the game's files. Godot runs for that export, compiles nothing, and can crash on sound code; publish-slice checks the pack.
        restore(Tool.WebRestore, web),
        build(Tool.WebBuild, 'web', web, '-p:WasmBuildOnlyAfterPublish=true', '-p:TwoDogAutoImport=false', '-p:TwoDogExportPack=false'),
        app(Tool.StagedTestsBuild, 'check-staged-tests', 'CheckStagedTests.cs'),
        app(Tool.PolicyBuild, 'verify-policy', 'VerifyPolicy.cs'),
        // It reads the index of the repository, the folder that it runs in.
        { tool: Tool.StagedTests, command: ['dotnet', 'run', '--file', path.join(snapshot, 'tools/anvil/CheckStagedTests.cs')], findings: stagedTestFindings },
        // The test program itself. `dotnet test` puts a host around it, which can abort after every test has passed, and which cuts off the reason.
        // They score the C# from the logs, and compare the list of the listed members with main's, which the snapshot does not hold.
        { tool: Tool.GateTests, environment: { CSHARP_STATIC_GATE_BINLOGS: logs, CSHARP_STATIC_GATE_REPOSITORY: repository },
            command: ['dotnet', path.join(snapshot, 'tools/CodeGate.Tests/bin/Debug/net10.0/CodeGate.Tests.dll'), '-reporter', 'json', '-noColor',
                ...GATE_CLASSES.flatMap(name => ['-class', name])],
            findings: gateTestFindings },
    ];
}

/**
 * Both outputs go to files. With pipes, a process that a tool leaves running would hold them open, and the end would not come.
 * Each tool leads a process group of its own (detached), so an interruption also ends the programs that the tool started.
 */
function execute({ command: [program = '', ...rest], environment }: Check, place: Place, raw: string): Promise<Run> {
    place.interrupted.throwIfAborted();
    const files = { stdout: `${raw}.out`, stderr: `${raw}.err` };
    const stdout = openSync(files.stdout, 'w'), stderr = openSync(files.stderr, 'w');
    const child = spawn(program, rest, { cwd: place.folder, env: { ...place.environment, ...environment }, stdio: ['ignore', stdout, stderr], detached: true });
    closeSync(stdout);
    closeSync(stderr);
    const end = (): void => {
        if (child.pid === undefined) return; // It never started.
        try { process.kill(-child.pid, 'SIGKILL'); } catch (error) {
            // It has just ended, and Node has not said so yet: macOS answers EPERM then, Linux ESRCH.
            if (!(error instanceof Error && 'code' in error && (error.code === 'EPERM' || error.code === 'ESRCH'))) throw error;
        }
    };
    place.interrupted.addEventListener('abort', end);
    const { promise, resolve: fulfil, reject } = Promise.withResolvers<Run>();
    child.on('error', reject);
    child.on('exit', (exitCode, signal) => {
        place.interrupted.removeEventListener('abort', end);
        fulfil({ exitCode, signal, stdout: takeText(files.stdout), stderr: takeText(files.stderr) });
    });
    return promise;
}

function takeText(file: string): string {
    const content = readFileSync(file, 'utf8');
    rmSync(file);
    return content;
}

const shorten = (message: string): string => message.replaceAll(/\s+/gu, ' ').trim().slice(0, LONGEST_MESSAGE);

/** A build repeats its errors at the end, and names files by their full path. */
function tidy(findings: readonly Finding[], root: string): Finding[] {
    const distinct = new Map(findings.map(({ rule, at, message }) => {
        const finding = { rule, at: at.startsWith(`${root}/`) ? path.relative(root, at) : at, message: shorten(message) };
        return [JSON.stringify(finding), finding];
    }));
    return [...distinct.values()];
}

/** How a run that failed ended, and what it said. .NET names an exception that nothing caught at the end, after everything else. */
function ending({ exitCode, stdout, stderr }: Run): string {
    const said = stderr.slice(Math.max(0, stderr.lastIndexOf('Unhandled exception'))).trim() || stdout;
    return exitCode === null ? said : `Exit code ${exitCode}. ${said}`;
}

/** Runs one tool. One that cannot start, fails without a finding or writes something else than its findings did not run properly: it never counts as clean. */
async function runCheck(step: Check, place: Place): Promise<Result> {
    const { tool } = step;
    const raw = path.join(place.reports, `${tool}.json`);
    let run: Run | undefined;
    try {
        run = await execute(step, place, raw);
        if (run.signal !== null) throw new Error(`It was ended by ${run.signal}.`);
        const findings = tidy(step.findings(run), process.cwd());
        if (run.exitCode !== 0 && findings.length === 0) throw new Error('It failed without a finding.');
        writeFileSync(raw, step.json? run.stdout : JSON.stringify(run));
        return { tool, raw, findings };
    } catch (error) {
        const fault = shorten(`${String(error)} ${run ? ending(run) : ''}`);
        writeFileSync(raw, JSON.stringify({ fault, ...run }));
        return { tool, raw, findings: [], fault };
    }
}

const allClean = (results: readonly Result[]): boolean => results.every(({ findings, fault }) => findings.length === 0 && fault === undefined);

async function runInOrder(steps: readonly Check[], place: Place): Promise<Result[]> {
    const results: Result[] = [];
    for (const step of steps) {
        results.push(await runCheck(step, place));
        if (!allClean(results)) break;
    }
    return results;
}

interface Outcome { readonly results: readonly Result[]; readonly notRun?: string | undefined }

function stepsLeft(steps: readonly Check[], results: readonly Result[]): string | undefined {
    const left = steps.slice(results.length).map(({ tool }) => tool);
    return left.length > 0 ? `${left.join(', ')}: an earlier step did not pass` : undefined;
}

/** Tries a lock without waiting, and returns the exit code: 0, LOCK_IS_TAKEN, or LOCK_FILE_IS_GONE when lockf gets a name. */
function tryLock(target: readonly string[], open: readonly number[]): number {
    const { status, error } = spawnSync(LOCKF, ['-s', '-t', '0', ...target], { stdio: ['ignore', 'ignore', 'inherit', ...open] });
    if (error) throw new Error(`The commit check needs ${LOCKF}, a program of macOS, to run one at a time.`, { cause: error });
    if (status !== 0 && status !== LOCK_IS_TAKEN && status !== LOCK_FILE_IS_GONE) throw new Error(`lockf ended with code ${status}.`);
    return status;
}

/**
 * Locks an open file, unless another process has it. Only this process keeps the file open, so the system frees the lock when this process
 * ends, in whatever way, and not before.
 */
const takeLock = (lock: number): boolean => tryLock(['3'], [lock]) === 0;

/**
 * Waits by the name of the file: then lockf sleeps in the system. Given an open file, it asks without a pause and keeps a processor busy.
 * Returns false when there is no such file.
 */
async function waitForLock(file: string, interrupted: AbortSignal): Promise<boolean> {
    const free: Promise<unknown[]> = once(spawn(LOCKF, ['-s', '-k', '-n', file, '/usr/bin/true'], { stdio: ['ignore', 'ignore', 'inherit'], signal: interrupted }), 'exit');
    const [code] = await free.catch((error: unknown) => {
        interrupted.throwIfAborted(); // Its reason says more than "The operation was aborted".
        throw error;
    });
    if (code !== 0 && code !== LOCK_FILE_IS_GONE) throw new Error(`lockf could not wait for ${file}.`);
    return code === 0;
}

/** Opens a file that always stays, and waits until this process has its lock. */
async function holdLock(file: string, interrupted: AbortSignal): Promise<number> {
    const lock = openSync(file, 'a+');
    while (!takeLock(lock)) {
        if (!await waitForLock(file, interrupted)) throw new Error(`${file} was removed while commit checks use it.`);
    }
    return lock;
}

/** How a check names itself: its worktree, and its process, which ends everything that it started when it is ended. */
const nameOfCheck = (repository: string): string => `${repository} (process ${process.pid}, since ${new Date().toLocaleTimeString('en-GB')})\n`;

/**
 * The check that wrote its name to a file, for the message only. A name counts while its process runs. There is none while the check has not
 * written it yet, or when its file is gone.
 */
function readName(file: string): string | undefined {
    let name: string;
    try { name = readFileSync(file, 'utf8').trim(); } catch (error) {
        if (error instanceof Error && 'code' in error && error.code === 'ENOENT') return undefined;
        throw error;
    }
    const id = /\(process (?<id>\d+),/u.exec(name)?.groups?.['id'];
    if (id === undefined) return undefined;
    try { process.kill(Number(id), 0); } catch { return undefined; } // It has ended.
    return name;
}

/** The files of the places before a check, the first in the line first, and its own, open and locked. */
interface PlaceInLine { readonly before: readonly string[]; readonly own: string; readonly lock: number }

/**
 * Takes the place at the end of the line: a file with the next number for its name. Its check keeps it locked, so the place ends with the
 * process, also when the computer restarts or another process gets the same process number. One check joins at a time, so two that arrive
 * together get two numbers, and nobody sees a place before it is locked. So a place without a lock is one whose check has ended: it goes away.
 */
async function joinLine(folder: string, repository: string, interrupted: AbortSignal): Promise<PlaceInLine> {
    const line = path.join(folder, 'commit-check-line');
    mkdirSync(line, { recursive: true });
    const door = await holdLock(path.join(folder, 'commit-check-line.lock'), interrupted);
    try {
        const numbers = readdirSync(line).map(Number).filter(number => Number.isInteger(number)).toSorted((one, other) => one - other);
        const before: string[] = [];
        for (const place of numbers.map(number => path.join(line, String(number)))) {
            if (tryLock(['-k', '-n', place, '/usr/bin/true'], []) === LOCK_IS_TAKEN) before.push(place);
            else rmSync(place, { force: true });
        }
        const own = path.join(line, String((numbers.at(-1) ?? 0) + 1));
        const lock = openSync(own, 'wx');
        if (!takeLock(lock)) throw new Error(`Another process has locked the new file ${own}.`);
        writeSync(lock, nameOfCheck(repository));
        return { before, own, lock };
    } finally { closeSync(door); }
}

/**
 * Waits until no other worktree of the repository has its commit checked: one check alone can keep the whole computer busy. First come, first
 * served: a check waits for every place before its own, and only then for the lock that the running check holds. A slow check is no failed
 * check, so the wait has no limit. It says its number in the line, and says it again when that or the running check changes.
 */
async function takeTurn(repository: string, interrupted: AbortSignal): Promise<void> {
    const folder = execFileSync('git', ['-C', repository, 'rev-parse', '--path-format=absolute', '--git-common-dir'], { encoding: 'utf8' }).trim();
    const file = path.join(folder, 'commit-check.lock');
    const { before, own, lock } = await joinLine(folder, repository, interrupted);
    let said: string | undefined;
    const sayPlace = (): void => {
        const ahead = before.map(place => readName(place)).filter(name => name !== undefined);
        const holder = readName(file);
        if (holder === undefined) return;
        const now = `number ${ahead.length + 1} in the line. Checked now: ${holder}.${ahead.length > 0 ? ` Ahead of it: ${ahead.join('; ')}.` : ''}`;
        if (now === said) return;
        said = now;
        console.error(`This commit check is ${now}`);
    };
    sayPlace();
    const look = setInterval(sayPlace, 1000);
    let running: number;
    try {
        for (const place of before) await waitForLock(place, interrupted);
        running = await holdLock(file, interrupted);
    } finally { clearInterval(look); }
    process.on('exit', () => { ftruncateSync(running); });
    ftruncateSync(running);
    // Everybody before this check has gone. Who was ended could not remove its own file, so whoever has the turn removes them all.
    for (const place of [...before, own]) rmSync(place, { force: true });
    closeSync(lock);
    writeSync(running, nameOfCheck(repository));
}

/** Ends the check, also while it waits, soon after the process that commits has ended: nobody takes its result any more. */
function endWithCommit(committer: number, interrupted: AbortSignal): AbortSignal {
    const gone = new AbortController();
    setInterval(() => {
        try { process.kill(committer, 0); } catch (error) { gone.abort(new Error(`The commit, process ${committer}, has ended.`, { cause: error })); }
    }, 1000).unref();
    return AbortSignal.any([interrupted, gone.signal]);
}

/** Ends the compiler server of this name and removes its socket. pkill answers 1 when there is none: no step has started it, or it has ended. */
function endCompiler(name: string): void {
    const { status, error } = spawnSync('pkill', ['-KILL', '-f', name]);
    if (status !== 0 && status !== 1) throw new Error(`The compiler server ${name} may still run.`, { cause: error });
    rmSync(`/tmp/${name}`, { force: true });
}

/**
 * Runs the C# steps with processes that no other build uses and that end here. MSBuild's would stay for hours, and no later check could use
 * them: each has its own folder. The usual compiler server serves every worktree, so one broken server would spoil them all. Without any
 * server each project starts the compiler anew, which takes minutes. The settings win over those of the shell that commits.
 */
async function runCSharp(checks: readonly Check[], repository: string, reports: string, interrupted: AbortSignal): Promise<Result[]> {
    const compiler = `commit-check-${randomUUID()}`;
    const environment = { ...process.env, MSBUILDDISABLENODEREUSE: '1', UseSharedCompilation: 'true', SharedCompilationId: compiler };
    try { return await runInOrder(checks, { folder: path.resolve(repository), reports, environment, interrupted }); } finally { endCompiler(compiler); }
}

/** The C# steps, and after them the typed steps. */
async function runBuilds(repository: string, reports: string, interrupted: AbortSignal): Promise<Outcome> {
    const checks = csharpChecks(process.cwd(), path.resolve(repository), mkdtempSync(path.join(reports, 'binlogs-')));
    const results = await runCSharp(checks, repository, reports, interrupted);
    if (allClean(results)) results.push(...await runTyped(reports, interrupted));
    return { results, notRun: stepsLeft([...checks, ...TYPED], results) };
}

/** JSON leaves out a count that is undefined. */
const firstFindings = (findings: readonly Finding[]): { findings: readonly Finding[]; more: number | undefined } =>
    ({ findings: findings.slice(0, MOST_FINDINGS), more: findings.length > MOST_FINDINGS ? findings.length - MOST_FINDINGS : undefined });

function report(results: readonly Result[], notRun?: string): ExitCode {
    const faults = results.flatMap(({ tool, fault, raw }) => (fault === undefined ? [] : [{ tool, reason: fault, raw }]));
    const issues = results.filter(result => result.findings.length > 0).map(({ tool, raw, findings }) => {
        const { findings: first, more } = firstFindings(findings);
        return { tool, findings: first, more, raw };
    });
    const ok = allClean(results);
    console.log(JSON.stringify({ ok, ...(faults.length > 0 && { faults }), ...(issues.length > 0 && { issues }), ...(notRun !== undefined && { notRun }) }));
    if (faults.length > 0) return ExitCode.NotRunProperly;
    return ok ? ExitCode.Clean : ExitCode.Findings;
}

/** Gives a run the tools of node_modules, in the current folder. */
async function withTools(reports: string, interrupted: AbortSignal, run: (place: Place) => Promise<Result[]>): Promise<Result[]> {
    // A tool that is ended cannot remove its own temporary files, so they go here. The C# steps keep
    // the computer's folder.
    const temporary = mkdtempSync(path.join(reports, 'temporary-'));
    const environment = { ...process.env, TMPDIR: temporary, PATH: `${path.join(process.cwd(), 'node_modules/.bin')}:${process.env['PATH'] ?? ''}` };
    const results = await run({ folder: process.cwd(), reports, environment, interrupted });
    rmSync(temporary, { recursive: true });
    return results;
}

const runTools = (checks: readonly Check[], reports: string, interrupted: AbortSignal): Promise<Result[]> =>
    withTools(reports, interrupted, place => Promise.all(checks.map(tool => runCheck(tool, place))));
const runTyped = (reports: string, interrupted: AbortSignal): Promise<Result[]> => withTools(reports, interrupted, place => runInOrder(TYPED, place));

/** The lines that this worktree adds since it left origin/main, committed or not, as [first, last] for each file. */
function addedLines(): Map<string, [first: number, last: number][]> {
    const git = (...args: string[]): string => execFileSync('git', ['-c', 'core.quotePath=false', ...args], { encoding: 'utf8', maxBuffer: 2 ** 28, stdio: 'pipe' });
    const base = git('merge-base', 'HEAD', 'origin/main').trim();
    const added = new Map<string, [first: number, last: number][]>();
    let lines: [number, number][] = [];
    // A line of a file starts with + or -, so only a heading matches.
    const headings = /^--- .*\n\+\+\+ (?<name>.*?)\t?\n(?=@@)|^@@ -\S+ \+(?<first>\d+)(?:,(?<count>\d+))? @@/gmu;
    const changed: Iterable<Match> = git('diff', '-M', '--unified=0', '--no-prefix', '--no-ext-diff', '--no-color', base).matchAll(headings);
    for (const { groups = {} } of changed) {
        if (groups['name'] === undefined) lines.push([Number(groups['first']), Number(groups['first']) + Number(groups['count'] ?? 1) - 1]);
        else added.set(groups['name'], lines = []);
    }
    for (const name of git('ls-files', '-z', '--others', '--exclude-standard').split('\0')) added.set(name, [[1, Infinity]]);
    return added;
}

/** The matches where at least half of the lines of one side are added, the longest first. */
function similarFindings(reportFile: string, added: ReturnType<typeof addedLines>): Finding[] {
    const sides = list(field(JSON.parse(takeText(reportFile)), 'duplicates')).map(match => ['firstFile', 'secondFile'].map(name => {
        const side = field(match, name);
        const file = text(field(side, 'name')), start = count(field(side, 'start')), end = count(field(side, 'end'));
        const covered = (added.get(file) ?? []).map(([first, last]) => Math.max(0, Math.min(last, end) - Math.max(first, start) + 1));
        return { place: `${file}:${start}-${end}`, length: end - start + 1, share: covered.reduce((sum, lines) => sum + lines, 0) / (end - start + 1) };
    }).toSorted((one, other) => other.share - one.share));
    return sides.filter(([one]) => one.share >= 0.5).toSorted(([one], [other]) => other.length - one.length)
        .map(([one, other]) => ({ rule: 'similar', at: one.place, message: `Similar to ${other.place}.` }));
}

/** Lists the similar code that the change adds. A match is a question for the review, so it never fails; only a fault does. */
export async function similar(interrupted: AbortSignal): Promise<void> {
    parseArgs({ options: {} });
    const added = addedLines();
    const reports = realpathSync(mkdtempSync(path.join(tmpdir(), 'similar-')));
    const [found] = await runTools([{ tool: Tool.SimilarCode, findings: () => similarFindings(path.join(reports, 'jscpd-report.json'), added),
        command: ['jscpd', '--config', 'tools/lint/jscpd.json', '--fail-on-empty', '--output', reports, '.'] }], reports, interrupted);
    if (interrupted.aborted) rmSync(reports, { recursive: true });
    interrupted.throwIfAborted();
    if (found.fault !== undefined) {
        process.exitCode = report([found]);
        return;
    }
    writeFileSync(found.raw, JSON.stringify(found.findings));
    const listed = 'matches where at least half of the lines of one side are new since origin/main';
    console.log(JSON.stringify({ ok: true, listed, ...(found.findings.length > 0 && { ...firstFindings(found.findings), raw: found.raw }) }));
    if (found.findings.length === 0) rmSync(reports, { recursive: true });
}

/** The quick tools, and for a commit everything after them. */
async function runFromTheStart(repository: string | undefined, reports: string, interrupted: AbortSignal): Promise<Outcome> {
    const quick = await runTools(QUICK, reports, interrupted);
    if (repository === undefined) {
        return { results: quick, notRun: `C# builds and gate tests: only a commit runs them; ${TYPED_NAMES}: they need the builds, so only a commit and GitHub run them` };
    }
    if (!allClean(quick)) return { results: quick, notRun: `C# builds and gate tests, ${TYPED_NAMES}: the tools before them did not pass` };
    // The C# build installs node_modules again, so it must not start while a quick tool runs.
    const builds = await runBuilds(repository, reports, interrupted);
    return { ...builds, results: [...quick, ...builds.results] };
}

async function runOnBuilt(reports: string, interrupted: AbortSignal): Promise<Outcome> {
    const results = await runTyped(reports, interrupted);
    return { results, notRun: ['quick tools, C# builds and gate tests: --built leaves them out', stepsLeft(TYPED, results)].filter(Boolean).join('; ') };
}

/** An interruption ends the running tools, starts no other one, leaves no file and is a fault of the whole check. */
export async function check(interruption: AbortSignal): Promise<void> {
    const { commit: repository, for: committer, built } = parseArgs({ options: { commit: { type: 'string' }, for: { type: 'string' }, built: { type: 'boolean' } } }).values;
    if (built && repository !== undefined) throw new Error('Give --commit or --built: a commit runs the typed steps itself.');
    if ((repository === undefined) !== (committer === undefined)) throw new Error('Give --commit <repository> together with --for <the process that commits>.');
    const interrupted = committer === undefined ? interruption : endWithCommit(Number(committer), interruption);
    if (repository !== undefined) await takeTurn(repository, interrupted);
    // A folder for this run alone, outside the tree: several runs may check one worktree, and a hook deletes its copy of the tree.
    const reports = realpathSync(mkdtempSync(path.join(tmpdir(), 'check-')));
    const { results, notRun } = built ? await runOnBuilt(reports, interrupted) : await runFromTheStart(repository, reports, interrupted);
    if (interrupted.aborted) rmSync(reports, { recursive: true });
    interrupted.throwIfAborted();
    const exitCode = report(results, notRun);
    process.exitCode = exitCode;
    if (exitCode === ExitCode.Clean) rmSync(reports, { recursive: true });
}
