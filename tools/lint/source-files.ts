// Which files the checks answer for.
import { execFileSync } from 'node:child_process';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';

/** Files of other projects, and saved evidence. */
const NOT_PROJECT_SOURCE = /^(?:\.agents|\.claude\/skills|_bmad|_bmad-output)\//u;

/**
 * Every file under the folder that its .gitignore files do not name; a person's own ignore file does not count. The commit hook runs the
 * checks in a copy of the tree that is not a repository, so an empty repository beside the folder answers in both places. Git's variables
 * from the hook would point it at the real one.
 */
export function sourceFiles(root: string, environment: NodeJS.ProcessEnv): string[] {
    const repository = mkdtempSync(path.join(tmpdir(), 'source-files-git-'));
    try {
        const env = Object.fromEntries(Object.entries(environment).filter(([name]) => !name.startsWith('GIT_')));
        const git = (...args: string[]): string => execFileSync('git', args, { cwd: root, env, encoding: 'utf8', maxBuffer: 2 ** 28 });
        git('init', '--quiet', repository);
        return git(`--git-dir=${path.join(repository, '.git')}`, '--work-tree=.', 'ls-files', '-z', '--others', '--exclude-per-directory=.gitignore')
            .split('\0').filter(file => file !== '' && !NOT_PROJECT_SOURCE.test(file));
    } finally { rmSync(repository, { recursive: true }); }
}
