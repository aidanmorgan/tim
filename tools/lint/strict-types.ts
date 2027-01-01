// Fails when strict type checking is switched off or misses a file: a TypeScript file in no checked project, a project without a
// strict option, a project that nothing checks, or a JavaScript file. TypeScript itself says which options and files a project has.
import { cpSync, existsSync, mkdirSync, mkdtempSync, realpathSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import ts from 'typescript';
import { sourceFiles } from './source-files.ts';

/** The file that holds the strict options. Every project extends it. */
const STRICT_OPTIONS = 'tools/strict-options.json';

/**
 * A project, with what checks it and the folder of the files it answers for: '' is every file that it holds, also by an import.
 * 'alsoOn' are options that it must have beside those of every project.
 */
interface Project { readonly checkedBy: string; readonly folder: string; readonly alsoOn: readonly string[] }

const RUNTIME = 'tsconfig.runtime.json';
/** What the player gets: every file outside tools/. The build's own project also holds the harnesses, which do not meet these options. */
const SHIPPED = 'tsconfig.shipped.json';
/** Every project. No required run compiles tools/e2e, so a file elsewhere that only tools/e2e imports is not checked. */
const PROJECTS: ReadonlyMap<string, Project> = new Map([
    [RUNTIME, { checkedBy: 'the build (tools/runtime/RuntimeTypeScript.targets)', folder: '', alsoOn: [] }],
    [SHIPPED, { checkedBy: 'the typed steps of tools/lint/check-tools.ts', folder: '',
        alsoOn: ['noUncheckedIndexedAccess', 'noPropertyAccessFromIndexSignature', 'exactOptionalPropertyTypes'] }],
    ['tools/lint/tsconfig.json', { checkedBy: 'npm run lint:check', folder: '', alsoOn: [] }],
    ['tools/e2e/tsconfig.json',
        { checkedBy: 'TypeCheckTests, which tools/E2eRunner/BrowserDeferral.cs defers to the browser phase', folder: 'tools/e2e/', alsoOn: [] }],
]);
/** The typed lint finds a project only by this name. It holds no file, and leads to the projects that do. */
const SIGNPOST = 'tsconfig.json';
const LEADS_TO = [SHIPPED, RUNTIME];

/** The files that are wrong on purpose, with the reason. No project holds them. */
const WRONG_ON_PURPOSE: ReadonlyMap<string, string> = new Map([
    ['tools/E2eRunner.Tests/Fixtures/import-error.test.ts', 'imports a module that does not exist, so that a suite fails to load'],
]);

/** Written here and not read from the options file: a line deleted there must be a finding. */
const MUST_BE_ON = ['strict', 'noImplicitOverride', 'noFallthroughCasesInSwitch', 'noImplicitReturns', 'noUnusedLocals', 'noUncheckedSideEffectImports'];
/** Without a value, TypeScript reports these two in an editor only. */
const MUST_BE_REFUSED = ['allowUnreachableCode', 'allowUnusedLabels'];
/** 'strict' turns these on, and a project can turn one off again. */
const PARTS_OF_STRICT = ['alwaysStrict', 'noImplicitAny', 'noImplicitThis', 'strictBindCallApply', 'strictBuiltinIteratorReturn', 'strictFunctionTypes',
    'strictNullChecks', 'strictPropertyInitialization', 'useUnknownInCatchVariables'];
/** Each of these leaves code unchecked. */
const MUST_NOT_BE_ON = ['allowJs', 'noCheck', 'skipLibCheck'];

/** What TypeScript makes of one project through 'extends', 'include' and imports. */
interface ResolvedProject { readonly options: ts.CompilerOptions; readonly references: string[]; readonly files: string[]; readonly problems: string[] }

function readProject(root: string, project: string): ResolvedProject {
    const problems: ts.Diagnostic[] = [];
    const host = { ...ts.sys, getCurrentDirectory: () => root, onUnRecoverableConfigFileDiagnostic: (problem: ts.Diagnostic) => { problems.push(problem); } };
    const parsed = ts.getParsedCommandLineOfConfigFile(path.join(root, project), undefined, host);
    problems.push(...parsed?.errors ?? []);
    const program = ts.createProgram(parsed?.fileNames ?? [], parsed?.options ?? {});
    return {
        options: parsed?.options ?? {},
        references: (parsed?.projectReferences ?? []).map(reference => path.relative(root, reference.path)),
        files: program.getSourceFiles().map(file => path.relative(root, file.fileName)),
        problems: problems.map(problem => ts.flattenDiagnosticMessageText(problem.messageText, ' ')),
    };
}

function optionFindings(project: string, options: ts.CompilerOptions, alsoOn: readonly string[]): string[] {
    const wrong = (names: readonly string[],isWrong: (value: unknown) => boolean, wanted: string): string[] => names.filter(name => isWrong(options[name]))
        .map(name => `${project}: '${name}' must be ${wanted}. Take the strict options from ${STRICT_OPTIONS} and override none.`);
    return [
        ...wrong(MUST_BE_ON, value => value !== true, 'true'),
        ...wrong(MUST_BE_REFUSED, value => value !== false, 'false'),
        ...wrong(PARTS_OF_STRICT, value => value === false, 'left on'),
        ...wrong(MUST_NOT_BE_ON, value => value === true, 'left off'),
        ...alsoOn.filter(name => options[name] !== true).map(name => `${project}: '${name}' must be true in this project.`),
    ];
}

function signpostFindings(root: string): string[] {
    const { files, references } = readProject(root, SIGNPOST);
    const right = files.length === 0 && LEADS_TO.every(project => references.includes(project));
    return right ? [] : [`${SIGNPOST}: it must hold no file and refer to ${LEADS_TO.join(' and ')}. The typed lint reads the projects through it.`];
}

function exceptionFindings(root: string, checked: ReadonlySet<string>): string[] {
    return [...WRONG_ON_PURPOSE.keys()].flatMap(file => {
        if (!existsSync(path.join(root, file))) return [`${file}: this file is gone. Remove it from the list of files that are wrong on purpose.`];
        return checked.has(file) ? [`${file}: a project checks this file. Remove it from the list of files that are wrong on purpose.`] : [];
    });
}

function findings(root: string, environment: NodeJS.ProcessEnv): string[] {
    const sources = sourceFiles(root, environment);
    const projects = [...PROJECTS].map(([path, { folder, alsoOn }]) => {
        const { options, files, problems } = readProject(root, path);
        return { path, folder, alsoOn, options, files, problems };
    });
    const checked = new Set(projects.flatMap(project => project.files.filter(file => file.startsWith(project.folder))));
    const shipped = new Set(projects.filter(project => project.path === SHIPPED).flatMap(project => project.files));
    return [
        ...projects.flatMap(({ path, problems }) => problems.map(problem => `${path}: ${problem}`)),
        ...projects.flatMap(({ path, options, alsoOn }) => optionFindings(path, options, alsoOn)),
        ...signpostFindings(root),
        ...[...checked].filter(file => sources.includes(file) && !file.startsWith('tools/') && !shipped.has(file))
            .map(file => `${file}: ${SHIPPED} does not hold this shipped file. Add it there.`),
        ...sources.filter(file => /^[tj]sconfig.*\.json$/u.test(path.basename(file)) && !PROJECTS.has(file) && file !== SIGNPOST)
            .map(file => `${file}: nothing checks this project. Have it checked, then add it to the projects in tools/lint/strict-types.ts.`),
        ...sources.filter(file => /\.[cm]?ts$/u.test(file) && !checked.has(file) && !WRONG_ON_PURPOSE.has(file))
            .map(file => `${file}: no project holds this file, so its types are not checked. Add it to a tsconfig.`),
        ...sources.filter(file => /\.(?:[cm]?jsx?|tsx)$/u.test(file)).map(file => `${file}: write TypeScript in a .ts file. The other checks do not read this one.`),
        ...exceptionFindings(root, checked),
    ];
}

/** One planted fault: the change to a sound folder, and the start of each finding it must give. */
interface Fault { readonly change: (write: (file: string, text: string) => void, remove: (file: string) => void) => void; readonly expected: readonly string[] }

function plantedProject(project: string, options: object, include = ['*.ts']): string {
    const own = Object.fromEntries((PROJECTS.get(project)?.alsoOn ?? []).map(option => [option, true]));
    return JSON.stringify({ extends: path.join(path.relative(path.dirname(project), path.dirname(STRICT_OPTIONS)) || '.', path.basename(STRICT_OPTIONS)).replace(/^(?!\.)/u, './'),
        compilerOptions: { noLib: true, types: [], ...own, ...options }, include });
}
const plantedSignpost = (projects: readonly string[], files: readonly string[] = []): string =>
    JSON.stringify({ files, references: projects.map(project => ({ path: `./${project}` })) });

/** Plants a sound folder with the real strict options, makes the change and returns the findings. The folder is also the person's home. */
function findingsAfter(change: Fault['change']): string[] {
    const folder = realpathSync(mkdtempSync(path.join(tmpdir(), 'strict-types-')));
    const write = (file: string, text: string): void => {
        mkdirSync(path.dirname(path.join(folder, file)), { recursive: true });
        writeFileSync(path.join(folder, file), text);
    };
    try {
        mkdirSync(path.join(folder, path.dirname(STRICT_OPTIONS)));
        cpSync(STRICT_OPTIONS, path.join(folder, STRICT_OPTIONS));
        for (const project of PROJECTS.keys()) {
            write(project, plantedProject(project, {}));
            write(path.join(path.dirname(project), 'sound.ts'), 'export const sound = 1;\n');
        }
        write(SIGNPOST, plantedSignpost(LEADS_TO));
        for (const file of WRONG_ON_PURPOSE.keys()) write(file, "import './missing.ts';\n");
        write('.gitignore', 'built.js\n');
        write('built.js', '');
        change(write, file => { rmSync(path.join(folder, file)); });
        return findings(folder, { ...process.env, HOME: folder });
    } finally { rmSync(folder, { recursive: true }); }
}

/** The check must find nothing in a sound folder, which holds an ignored build output, and must name the file of each planted fault. */
function checkItself(): void {
    const e2e = 'tools/e2e/tsconfig.json';
    const lint = 'tools/lint/tsconfig.json';
    const [exception = ''] = WRONG_ON_PURPOSE.keys();
    const faults: Fault[] = [
        { change: () => {}, expected: [] },
        { change: write => { write('tools/other/missed.ts', 'export const missed = 1;\n'); }, expected: ['tools/other/missed.ts: no project'] },
        { change: write => { write(STRICT_OPTIONS, '{ "compilerOptions": {} }'); },
            expected: [...PROJECTS.keys()].flatMap(project => [...MUST_BE_ON, ...MUST_BE_REFUSED].map(option => `${project}: '${option}'`)) },
        { change: write => { write(e2e, plantedProject(e2e, { noImplicitReturns: false })); }, expected: [`${e2e}: 'noImplicitReturns'`] },
        { change: write => { write(e2e, plantedProject(e2e, { strictNullChecks: false })); }, expected: [`${e2e}: 'strictNullChecks'`] },
        { change: write => { write(e2e, plantedProject(e2e, { noCheck: true })); }, expected: [`${e2e}: 'noCheck'`] },
        ...(PROJECTS.get(SHIPPED)?.alsoOn ?? []).map(option => ({
            change: (write: (file: string, text: string) => void) => { write(SHIPPED, plantedProject(SHIPPED, { [option]: false })); }, expected: [`${SHIPPED}: '${option}'`] })),
        { change: write => { write('page/wwwroot/start.ts', 'export const start = 1;\n'); write(RUNTIME, plantedProject(RUNTIME, {}, ['*.ts', 'page/**/*.ts'])); },
            expected: [`page/wwwroot/start.ts: ${SHIPPED}`] },
        ...LEADS_TO.map(project => ({
            change: (write: (file: string, text: string) => void) => { write(SIGNPOST, plantedSignpost([project])); }, expected: [`${SIGNPOST}: it must`] })),
        { change: write => { write(SIGNPOST, plantedSignpost(LEADS_TO, ['sound.ts'])); }, expected: [`${SIGNPOST}: it must`] },
        { change: write => { write('tools/other/tsconfig.json', '{ "files": [] }'); }, expected: ['tools/other/tsconfig.json: nothing checks'] },
        { change: write => { write('tools/stray.js', ''); }, expected: ['tools/stray.js: write TypeScript'] },
        { change: write => { write(lint, plantedProject(lint, { jsx: 'preserve' })); write('tools/lint/view.tsx', 'export const view = 1;\n');
            write('tools/lint/sound.ts', "import './view';\n"); }, expected: ['tools/lint/view.tsx: write TypeScript'] },
        { change: write => { write('.gitconfig', '[core]\n\texcludesFile = ~/personal-ignore\n'); write('personal-ignore', 'stray.js\n'); write('tools/stray.js', ''); },
            expected: ['tools/stray.js: write TypeScript'] },
        { change: write => { write('tools/other/shared.ts', 'export const shared = 1;\n'); write('tools/e2e/sound.ts', "import '../other/shared';\n"); },
            expected: ['tools/other/shared.ts: no project'] },
        { change: (_, remove) => { remove(exception); }, expected: [`${exception}: this file is gone`] },
    ];
    const wrong = faults.flatMap(({ change, expected }) => {
        const reported = findingsAfter(change);
        const right = reported.length === expected.length && expected.every(start => reported.some(finding => finding.startsWith(start)));
        return right ? [] : [`The findings must be [${expected.join('; ')}], not: [${reported.join('; ')}]`];
    });
    if (wrong.length > 0) throw new Error(wrong.join('\n'));
}

function main(): void {
    checkItself();
    const reported = findings(process.cwd(), process.env);
    for (const finding of reported) console.error(finding);
    console.log(`Strict types: ${PROJECTS.size} projects, ${reported.length} findings.`);
    process.exitCode = reported.length === 0 ? 0 : 1;
}

main();
