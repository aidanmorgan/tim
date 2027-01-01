// Refuses an agent's shell command that would skip the Git hooks. .claude/hooks/no-hook-bypass.sh starts it with the tool call on the
// standard input. It reads the command as a shell does: quoted text and here-documents pass, and every unquoted `git` starts a git command.
// It does not follow an alias, a script, `sh -c`, `eval`, a GIT_CONFIG_ variable or a word that the shell builds itself (a variable, a
// substitution, a brace expansion); pre-push and GitHub check those commits.
import { readFileSync } from 'node:fs';

/** A word without its quotes, and whether it starts with one. */
interface Word { readonly text: string; readonly isQuoted: boolean }

/** The simple commands of a shell text. */
class ShellReader {
    readonly commands: Word[][] = [[]];
    private readonly source: string;
    private position = 0;
    private word: Word | undefined;
    private isRedirectTarget = false;
    /** The end lines of the here-documents whose text starts on the next line, and the operator of the one whose end word comes next. */
    private readonly hereDocuments: { readonly end: string; readonly dropsTabs: boolean }[] = [];
    private hereOperator: string | undefined;

    constructor(source: string) { this.source = source; }

    /** Reads up to the end sign of this level: a closing bracket, a back quote, or the end of the text. */
    read(end?: string): void {
        while (this.position < this.source.length) {
            const sign = this.source.charAt(this.position);
            if (sign === end) break;
            if (!(this.readRedirect() || this.readQuoted() || this.readSubstitution() || this.readSeparator())) this.append(this.take(/[^]/yu) ?? '');
        }
        this.endCommand();
        this.position++;
    }

    private take(pattern: RegExp): string | undefined {
        pattern.lastIndex = this.position;
        const found = pattern.exec(this.source)?.[0];
        this.position += found?.length ?? 0;
        return found;
    }

    private append(text: string, isQuoted = false): void { this.word = { text: (this.word?.text ?? '') + text, isQuoted: this.word?.isQuoted ?? isQuoted }; }

    private endWord(): void {
        const { word } = this;
        this.word = undefined;
        if (word === undefined) return;
        if (this.hereOperator !== undefined) this.hereDocuments.push({ end: word.text, dropsTabs: this.hereOperator === '<<-' });
        else if (!this.isRedirectTarget) this.commands.at(-1)?.push(word);
        this.isRedirectTarget = false;
        this.hereOperator = undefined;
    }

    private endCommand(): void {
        this.endWord();
        this.commands.push([]);
    }

    /** The file of a redirection is no word of the command. */
    private readRedirect(): boolean {
        const operator = this.take(this.word === undefined ? /\d*(?:<<<|<<-?|&>>?|[<>]&|<>|>>|>\||[<>](?!\())/yu : /<<<|<<-?|&>>?|[<>]&|<>|>>|>\||[<>](?!\()/yu);
        if (operator === undefined) return false;
        this.endWord();
        this.isRedirectTarget = true;
        this.hereOperator = /(?<!<)<<-?$/u.exec(operator)?.[0];
        return true;
    }

    private readQuoted(): boolean {
        // In $'...' a backslash escapes the next sign; in '...' it is a sign like any other.
        const plain = this.take(/\$'(?:[^'\\]|\\[^])*'?/yu)?.slice(1).replaceAll(/\\(?<sign>[^])|'/gu, '$<sign>') ?? this.take(/'[^']*'?/yu)?.replaceAll("'", '');
        if (plain !== undefined) {
            this.append(plain, true);
            return true;
        }
        const escaped = this.take(/\\[^]?/yu);
        if (escaped !== undefined) {
            if (escaped !== '\\\n') this.append(escaped.slice(1));
            return true;
        }
        if (this.take(/\$?"/yu) === undefined) return false;
        this.append('', true);
        while (this.position < this.source.length && this.take(/"/yu) === undefined) this.readInsideQuotes();
        return true;
    }

    private readInsideQuotes(): void {
        const escaped = this.take(/\\["\\$`\n]/yu);
        if (escaped !== undefined) this.append(escaped.slice(1));
        else if (!this.readSubstitution()) this.append(this.take(/[^]/yu) ?? '');
    }

    /** The commands inside $(...) and back quotes are read too. What they print is not known, so they add nothing to the word. */
    private readSubstitution(): boolean {
        const start = this.take(/[$<>]\(|`/yu);
        if (start === undefined) return false;
        const outer = { word: this.word ?? { text: '', isQuoted: false }, command: this.commands.length - 1, isRedirectTarget: this.isRedirectTarget, hereOperator: this.hereOperator };
        this.word = undefined;
        this.isRedirectTarget = false;
        this.hereOperator = undefined;
        this.commands.push([]);
        this.read(start === '`' ? '`' : ')');
        this.commands.push(...this.commands.splice(outer.command, 1));
        this.word = outer.word;
        this.isRedirectTarget = outer.isRedirectTarget;
        this.hereOperator = outer.hereOperator;
        return true;
    }

    private readSeparator(): boolean {
        if (this.take(/[ \t\r]+/yu) !== undefined) this.endWord();
        else if (this.take(/\n/yu) !== undefined) {
            this.endCommand();
            for (const { end, dropsTabs } of this.hereDocuments.splice(0)) this.skipHereDocument(end, dropsTabs);
        } else if (this.take(/[;&|)]/yu) !== undefined) this.endCommand();
        else if (this.word === undefined && this.take(/\(/yu) !== undefined) this.read(')');
        else return this.word === undefined && this.take(/#[^\n]*/yu) !== undefined;
        return true;
    }

    /** Without an end line it was no here-document but a shift, as in $((1<<2)), and the lines that follow are commands. */
    private skipHereDocument(end: string, dropsTabs: boolean): void {
        const lines = this.source.slice(this.position).split('\n');
        const last = lines.findIndex(line => (dropsTabs ? line.replace(/^\t+/u, '') : line) === end);
        this.position += lines.slice(0, last + 1).join('\n').length;
    }
}

/** The first skips every check of Anvil. The second makes the commit hook run its working-tree copy instead of the staged one. */
const SKIPPING_VARIABLE = /^(?:ANVIL_SKIP_HOOKS|CSHARP_GATE_STAGED_HOOK)=/u;
const HOOKS_PATH = 'core.hookspath';
/** The options that take the next word as their value. In one word of short options, the rest of it is the value of the first such letter. */
const GIT_VALUES = new Set(['-C', '-c', '--git-dir', '--work-tree', '--namespace', '--config-env', '--attr-source']);
/** The commands that can skip a hook. `n` is short for it with commit alone: elsewhere it means --dry-run or --no-stat. */
const VALUES = new Map([
    ['commit', { letters: 'mFCctUSu', long: ['--message', '--file', '--author', '--date', '--cleanup', '--trailer', '--fixup', '--squash', '--reuse-message', '--reedit-message', '--template', '--pathspec-from-file'] }],
    ['merge', { letters: 'mFsXS', long: ['--message', '--file', '--cleanup', '--strategy', '--strategy-option', '--into-name'] }],
    ['pull', { letters: 'sXSj', long: ['--cleanup', '--strategy', '--strategy-option', '--jobs'] }],
    ['push', { letters: 'o', long: ['--push-option', '--receive-pack', '--exec', '--repo'] }],
]);
/** Of those letters, the ones whose value can only be in the same word. */
const ATTACHED_ONLY = 'Su';

function skipsWithOption(subcommand: string, words: readonly string[]): boolean {
    const values = VALUES.get(subcommand);
    if (values === undefined) return false;
    for (let index = 0; index < words.length; index++) {
        const word = words[index] ?? '';
        if (word === '--') return false;
        // Git takes a long option by its first letters too, as long as they are clear.
        if (/^--no-veri(?:fy?)?$/u.test(word)) return true;
        if (values.long.includes(word)) index++;
        else if (/^-\w/u.test(word)) {
            let value = 0;
            while (value < word.length && !values.letters.includes(word.charAt(value))) value++;
            if (subcommand === 'commit' && word.slice(0, value).includes('n')) return true;
            if (value === word.length - 1 && !ATTACHED_ONLY.includes(word.charAt(value))) index++;
        }
    }
    return false;
}

/** Reading the setting is no way round the hooks; giving it a value or removing it is. */
function changesHooksPath(words: readonly string[]): boolean {
    const names = words.filter(word => !word.startsWith('-'));
    const key = names.findIndex(word => word.toLowerCase() === HOOKS_PATH);
    if (key === -1 || words.some(word => word.startsWith('--get')) || names[0] === 'get') return false;
    return key < names.length - 1 || ['set', 'unset'].includes(names[0] ?? '') || words.some(word => /^--(?:unset|add|replace)/u.test(word));
}

/**
 * Every unquoted `git` starts a git command, whatever stands before it (env, sudo, xargs, rtk): no list of such programs is complete.
 * A quoted one is a text, unless it is the first word.
 */
function skipsHooks(command: readonly Word[]): boolean {
    const words = command.map(({ text }) => text);
    return command.some(({ text, isQuoted }, index) => (!isQuoted || index === 0)
        && (SKIPPING_VARIABLE.test(text) || (/(?:^|\/)git$/u.test(text) && gitSkipsHooks(words.slice(index + 1)))));
}

/** Takes the words after `git`. */
function gitSkipsHooks(words: readonly string[]): boolean {
    for (let index = 0; index < words.length; index++) {
        const word = words[index] ?? '';
        if (!word.startsWith('-')) {
            const rest = words.slice(index + 1);
            return word === 'config' ? changesHooksPath(rest) : skipsWithOption(word, rest);
        }
        const takesValue = GIT_VALUES.has(word);
        const setting = takesValue ? words.at(index + 1) : word.replace(/^--config-env=/u, '');
        if ((word === '-c' || word.startsWith('--config-env')) && setting?.toLowerCase().startsWith(HOOKS_PATH)) return true;
        if (takesValue) index++;
    }
    return false;
}

function commandOf(call: unknown): string {
    if (typeof call === 'object' && call !== null && 'tool_input' in call) {
        const { tool_input: input } = call;
        if (typeof input === 'object' && input !== null && 'command' in input && typeof input.command === 'string') return input.command;
    }
    throw new Error('The tool call has no command.');
}

function main(): void {
    const reader = new ShellReader(commandOf(JSON.parse(readFileSync(0, 'utf8'))));
    reader.read();
    if (!reader.commands.some(skipsHooks)) return;
    console.log(JSON.stringify({ hookSpecificOutput: { hookEventName: 'PreToolUse', permissionDecision: 'deny',
        permissionDecisionReason: 'This command would skip the Git hooks, and no code check may be skipped. Run it without that option, setting or variable, and fix what the hook reports.' } }));
}

main();
