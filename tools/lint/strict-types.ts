// Fails when strict type checking is switched off or misses a file: a TypeScript file in no checked project, a project without a
// strict option, a project that nothing checks, or a JavaScript file. TypeScript itself says which options and files a project has.
import { execFileSync } from 'node:child_process';
import { cpSync, existsSync, mkdirSync, mkdtempSync, realpathSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { basename, dirname, join, relative } from 'node:path';
import ts from 'typescript';

/** The file that holds the strict options. Every project extends it. */
const STRICT_OPTIONS = 'tools/strict-options.json';

/** A project, with what checks it and the folder of the files it answers for: '' is every file that it holds, also by an import. */
interface Project { readonly checkedBy: string; readonly folder: string }

/** Every project. No required run compiles tools/e2e, so a file elsewhere that only tools/e2e imports is not checked. */
const PROJECTS: ReadonlyMap<string, Project> = new Map([
    ['tsconfig.runtime.json', { checkedBy: 'the build (tools/runtime/RuntimeTypeScript.targets)', folder: '' }],
    ['tools/lint/tsconfig.json', { checkedBy: 'npm run lint:check', folder: '' }],
    ['tools/e2e/tsconfig.json',
        { checkedBy: 'TypeCheckTests, which tools/E2eRunner/BrowserDeferral.cs defers to the browser phase', folder: 'tools/e2e/' }],
]);

/** The files that are wrong on purpose, with the reason. No project holds them. */
const WRONG_ON_PURPOSE: ReadonlyMap<string, string> = new Map([
    ['tools/E2eRunner.Tests/Fixtures/import-error.test.ts', 'imports a module that does not exist, so that a suite fails to load'],
]);

/** Files of other projects, and saved evidence. */
const NOT_PROJECT_SOURCE = /^(\.agents|\.claude\/skills|_bmad|_bmad-output)\//;

/** Written here and not read from the options file: a line deleted there must be a finding. */
const MUST_BE_ON = ['strict', 'noImplicitOverride', 'noFallthroughCasesInSwitch', 'noImplicitReturns', 'noUnusedLocals', 'noUncheckedSideEffectImports'];
/** Without a value, TypeScript reports these two in an editor only. */
const MUST_BE_REFUSED = ['allowUnreachableCode', 'allowUnusedLabels'];
/** 'strict' turns these on, and a project can turn one off again. */
const PARTS_OF_STRICT = ['alwaysStrict', 'noImplicitAny', 'noImplicitThis', 'strictBindCallApply', 'strictBuiltinIteratorReturn', 'strictFunctionTypes',
    'strictNullChecks', 'strictPropertyInitialization', 'useUnknownInCatchVariables'];
/** Each of these leaves code unchecked. */
const MUST_NOT_BE_ON = ['allowJs', 'noCheck', 'skipLibCheck'];

/**
 * Every file under the folder that its .gitignore files do not name; a person's own ignore file does not count. The commit hook runs this
 * in a copy of the tree that is not a repository, so an empty repository beside the folder answers in both places. Git's variables from
 * the hook would point it at the real one.
 */
function sourceFiles(root: string, environment: NodeJS.ProcessEnv) {
    const repository = mkdtempSync(join(tmpdir(), 'strict-types-git-'));
    try {
        const env = Object.fromEntries(Object.entries(environment).filter(([name]) => !name.startsWith('GIT_')));
        const git = (...args: string[]) => execFileSync('git', args, { cwd: root, env, encoding: 'utf8', maxBuffer: 2 ** 28 });
        git('init', '--quiet', repository);
        return git(`--git-dir=${join(repository, '.git')}`, '--work-tree=.', 'ls-files', '-z', '--others', '--exclude-per-directory=.gitignore')
            .split('\0').filter(file => file !== '' && !NOT_PROJECT_SOURCE.test(file));
    } finally { rmSync(repository, { recursive: true }); }
}

/** The options and files of one project, as TypeScript resolves them through 'extends', 'include' and imports. */
function readProject(root: string, project: string) {
    const problems: ts.Diagnostic[] = [];
    const host = { ...ts.sys, getCurrentDirectory: () => root, onUnRecoverableConfigFileDiagnostic: (problem: ts.Diagnostic) => { problems.push(problem); } };
    const parsed = ts.getParsedCommandLineOfConfigFile(join(root, project), undefined, host);
    problems.push(...parsed?.errors ?? []);
    const program = ts.createProgram(parsed?.fileNames ?? [], parsed?.options ?? {});
    return {
        options: parsed?.options ?? {},
        files: program.getSourceFiles().map(file => relative(root, file.fileName)),
        problems: problems.map(problem => ts.flattenDiagnosticMessageText(problem.messageText, ' ')),
    };
}

function optionFindings(project: string, options: ts.CompilerOptions) {
    const wrong = (names: string[], isWrong: (value: unknown) => boolean, wanted: string) => names.filter(name => isWrong(options[name]))
        .map(name => `${project}: '${name}' must be ${wanted}. Take the strict options from ${STRICT_OPTIONS} and override none.`);
    return [
        ...wrong(MUST_BE_ON, value => value !== true, 'true'),
        ...wrong(MUST_BE_REFUSED, value => value !== false, 'false'),
        ...wrong(PARTS_OF_STRICT, value => value === false, 'left on'),
        ...wrong(MUST_NOT_BE_ON, value => value === true, 'left off'),
    ];
}

function exceptionFindings(root: string, checked: ReadonlySet<string>) {
    return [...WRONG_ON_PURPOSE.keys()].flatMap(file => {
        if (!existsSync(join(root, file))) return [`${file}: this file is gone. Remove it from the list of files that are wrong on purpose.`];
        return checked.has(file) ? [`${file}: a project checks this file. Remove it from the list of files that are wrong on purpose.`] : [];
    });
}

function findings(root: string, environment: NodeJS.ProcessEnv) {
    const sources = sourceFiles(root, environment);
    const projects = [...PROJECTS].map(([path, { folder }]) => ({ path, folder, ...readProject(root, path) }));
    const checked = new Set(projects.flatMap(project => project.files.filter(file => file.startsWith(project.folder))));
    return [
        ...projects.flatMap(project => [...project.problems.map(problem => `${project.path}: ${problem}`), ...optionFindings(project.path, project.options)]),
        ...sources.filter(file => /^[tj]sconfig.*\.json$/.test(basename(file)) && !PROJECTS.has(file))
            .map(file => `${file}: nothing checks this project. Have it checked, then add it to the projects in tools/lint/strict-types.ts.`),
        ...sources.filter(file => /\.[cm]?ts$/.test(file) && !checked.has(file) && !WRONG_ON_PURPOSE.has(file))
            .map(file => `${file}: no project holds this file, so its types are not checked. Add it to a tsconfig.`),
        ...sources.filter(file => /\.([cm]?jsx?|tsx)$/.test(file)).map(file => `${file}: write TypeScript in a .ts file. The other checks do not read this one.`),
        ...exceptionFindings(root, checked),
    ];
}

/** One planted fault: the change to a sound folder, and the start of each finding it must give. */
interface Fault { readonly change: (write: (file: string, text: string) => void, remove: (file: string) => void) => void; readonly expected: readonly string[] }

function plantedProject(project: string, options: object) {
    return JSON.stringify({ extends: join(relative(dirname(project), dirname(STRICT_OPTIONS)) || '.', basename(STRICT_OPTIONS)).replace(/^(?!\.)/, './'),
        compilerOptions: { noLib: true, types: [], ...options }, include: ['*.ts'] });
}

/** Plants a sound folder with the real strict options, makes the change and returns the findings. The folder is also the person's home. */
function findingsAfter(change: Fault['change']) {
    const folder = realpathSync(mkdtempSync(join(tmpdir(), 'strict-types-')));
    const write = (file: string, text: string) => {
        mkdirSync(dirname(join(folder, file)), { recursive: true });
        writeFileSync(join(folder, file), text);
    };
    try {
        mkdirSync(join(folder, dirname(STRICT_OPTIONS)));
        cpSync(STRICT_OPTIONS, join(folder, STRICT_OPTIONS));
        for (const project of PROJECTS.keys()) {
            write(project, plantedProject(project, {}));
            write(join(dirname(project), 'sound.ts'), 'export const sound = 1;\n');
        }
        for (const file of WRONG_ON_PURPOSE.keys()) write(file, "import './missing.ts';\n");
        write('.gitignore', 'built.js\n');
        write('built.js', '');
        change(write, file => { rmSync(join(folder, file)); });
        return findings(folder, { ...process.env, HOME: folder });
    } finally { rmSync(folder, { recursive: true }); }
}

/** The check must find nothing in a sound folder, which holds an ignored build output, and must name the file of each planted fault. */
function checkItself() {
    const e2e = 'tools/e2e/tsconfig.json';
    const lint = 'tools/lint/tsconfig.json';
    const [exception = ''] = WRONG_ON_PURPOSE.keys();
    const faults: Fault[] = [
        { change: () => undefined, expected: [] },
        { change: write => { write('tools/other/missed.ts', 'export const missed = 1;\n'); }, expected: ['tools/other/missed.ts: no project'] },
        { change: write => { write(STRICT_OPTIONS, '{ "compilerOptions": {} }'); },
            expected: [...PROJECTS.keys()].flatMap(project => [...MUST_BE_ON, ...MUST_BE_REFUSED].map(option => `${project}: '${option}'`)) },
        { change: write => { write(e2e, plantedProject(e2e, { noImplicitReturns: false })); }, expected: [`${e2e}: 'noImplicitReturns'`] },
        { change: write => { write(e2e, plantedProject(e2e, { strictNullChecks: false })); }, expected: [`${e2e}: 'strictNullChecks'`] },
        { change: write => { write(e2e, plantedProject(e2e, { noCheck: true })); }, expected: [`${e2e}: 'noCheck'`] },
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

function main() {
    checkItself();
    const reported = findings(process.cwd(), process.env);
    for (const finding of reported) console.error(finding);
    console.log(`Strict types: ${PROJECTS.size} projects, ${reported.length} findings.`);
    process.exitCode = reported.length === 0 ? 0 : 1;
}

main();
