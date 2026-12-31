// Refuses an agent's shell command that would skip the Git hooks. .claude/hooks/no-hook-bypass.sh starts it with the tool call on the
// standard input. It reads the command as a shell does, so the same words in a commit message, a search or a file's text are let through.
// It does not follow an alias, a script, `sh -c`, `eval` or a GIT_CONFIG_ variable; pre-push and GitHub check those commits.
import { readFileSync } from 'node:fs';

/** The simple commands of a shell text, each as its words without quotes. */
class ShellReader {
    readonly commands: string[][] = [[]];
    private readonly source: string;
    private position = 0;
    private word: string | undefined;
    private isRedirectTarget = false;
    /** The end lines of the here-documents whose text starts on the next line. */
    private hereDocuments: string[] = [];
    private readsHereDocument = false;

    constructor(source: string) { this.source = source; }

    /** Reads up to the end sign of this level: a closing bracket, a back quote, or the end of the text. */
    read(end?: string) {
        while (this.position < this.source.length) {
            const sign = this.source.charAt(this.position);
            if (sign === end) break;
            if (!(this.readRedirect() || this.readQuoted() || this.readSubstitution() || this.readSeparator())) this.append(this.take(/[^]/y) ?? '');
        }
        this.endCommand();
        this.position++;
    }

    private take(pattern: RegExp) {
        pattern.lastIndex = this.position;
        const found = pattern.exec(this.source)?.[0];
        this.position += found?.length ?? 0;
        return found;
    }

    private append(text: string) { this.word = (this.word ?? '') + text; }

    private endWord() {
        const { word } = this;
        this.word = undefined;
        if (word === undefined) return;
        if (this.readsHereDocument) this.hereDocuments.push(word);
        else if (!this.isRedirectTarget) this.commands.at(-1)?.push(word);
        this.isRedirectTarget = false;
        this.readsHereDocument = false;
    }

    private endCommand() {
        this.endWord();
        this.commands.push([]);
    }

    /** The file of a redirection is no word of the command. */
    private readRedirect() {
        const operator = this.take(this.word === undefined ? /\d*(?:<<<|<<-?|&>>?|[<>]&|<>|>>|>\||[<>](?!\())/y : /<<<|<<-?|&>>?|[<>]&|<>|>>|>\||[<>](?!\()/y);
        if (operator === undefined) return false;
        this.endWord();
        this.isRedirectTarget = true;
        this.readsHereDocument = /<<-?$/.test(operator);
        return true;
    }

    private readQuoted() {
        const plain = this.take(/'[^']*'?/y);
        if (plain !== undefined) {
            this.append(plain.replaceAll("'", ''));
            return true;
        }
        const escaped = this.take(/\\[^]?/y);
        if (escaped !== undefined) {
            if (escaped !== '\\\n') this.append(escaped.slice(1));
            return true;
        }
        if (this.take(/"/y) === undefined) return false;
        this.append('');
        while (this.position < this.source.length && this.take(/"/y) === undefined) this.readInsideQuotes();
        return true;
    }

    private readInsideQuotes() {
        const escaped = this.take(/\\["\\$`\n]/y);
        if (escaped !== undefined) this.append(escaped.slice(1));
        else if (!this.readSubstitution()) this.append(this.take(/[^]/y) ?? '');
    }

    /** The commands inside $(...) and back quotes are read too. What they print is not known, so they add nothing to the word. */
    private readSubstitution() {
        const start = this.take(/[$<>]\(|`/y);
        if (start === undefined) return false;
        const outer = { word: this.word ?? '', command: this.commands.length - 1, isRedirectTarget: this.isRedirectTarget, readsHereDocument: this.readsHereDocument };
        this.word = undefined;
        this.isRedirectTarget = false;
        this.readsHereDocument = false;
        this.commands.push([]);
        this.read(start === '`' ? '`' : ')');
        this.commands.push(...this.commands.splice(outer.command, 1));
        this.word = outer.word;
        this.isRedirectTarget = outer.isRedirectTarget;
        this.readsHereDocument = outer.readsHereDocument;
        return true;
    }

    private readSeparator() {
        if (this.take(/[ \t\r]+/y) !== undefined) this.endWord();
        else if (this.take(/\n/y) !== undefined) {
            this.endCommand();
            for (const end of this.hereDocuments.splice(0)) this.skipHereDocument(end);
        } else if (this.take(/[;&|)]/y) !== undefined) this.endCommand();
        else if (this.word === undefined && this.take(/\(/y) !== undefined) this.read(')');
        else return this.word === undefined && this.take(/#[^\n]*/y) !== undefined;
        return true;
    }

    private skipHereDocument(end: string) {
        while (this.position < this.source.length) {
            const line = this.take(/[^\n]*\n?/y) ?? '';
            if (line.trim() === end) return;
        }
    }
}

/** Words that may stand before a command: the shell's own, and programs that start another one. */
const BEFORE_A_COMMAND = new Set(['!', '{', 'if', 'then', 'elif', 'else', 'while', 'until', 'do', 'time', 'command', 'builtin', 'exec', 'env', 'nice', 'nohup', 'caffeinate', 'timeout', 'sudo', 'xargs']);
const SETS_A_VARIABLE = new Set(['export', 'declare', 'typeset']);
/** The first skips every check of Anvil. The second makes the commit hook run its working-tree copy instead of the staged one. */
const SKIPPING_VARIABLE = /^(?:ANVIL_SKIP_HOOKS|CSHARP_GATE_STAGED_HOOK)=/;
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

/** The words of a git command after the word `git`, or undefined for another command. */
function gitWords(command: readonly string[]) {
    const start = command.findIndex(word => !(BEFORE_A_COMMAND.has(word) || /^(?:-|\w+=|\d)/.test(word)));
    return /(?:^|\/)git$/.test(command[start] ?? '') ? command.slice(start + 1) : undefined;
}

function setsSkippingVariable(command: readonly string[]) {
    const start = command.findIndex(word => !(BEFORE_A_COMMAND.has(word) || SETS_A_VARIABLE.has(word) || /^(?:-|\w+=|\d)/.test(word)));
    return command.slice(0, start === -1 ? undefined : start).some(word => SKIPPING_VARIABLE.test(word));
}

function skipsWithOption(subcommand: string, words: readonly string[]) {
    const values = VALUES.get(subcommand);
    if (values === undefined) return false;
    for (let index = 0; index < words.length; index++) {
        const word = words[index] ?? '';
        if (word === '--') return false;
        // Git takes a long option by its first letters too, as long as they are clear.
        if (/^--no-veri(?:fy?)?$/.test(word)) return true;
        if (values.long.includes(word)) index++;
        else if (/^-\w/.test(word)) {
            const value = [...word].findIndex(letter => values.letters.includes(letter));
            if (subcommand === 'commit' && word.slice(0, value === -1 ? undefined : value).includes('n')) return true;
            if (value === word.length - 1 && !ATTACHED_ONLY.includes(word.charAt(value))) index++;
        }
    }
    return false;
}

/** Reading the setting is no way round the hooks; giving it a value or removing it is. */
function changesHooksPath(words: readonly string[]) {
    const names = words.filter(word => !word.startsWith('-'));
    const key = names.findIndex(word => word.toLowerCase() === HOOKS_PATH);
    if (key === -1 || words.some(word => word.startsWith('--get')) || names[0] === 'get') return false;
    return key < names.length - 1 || ['set', 'unset'].includes(names[0] ?? '') || words.some(word => /^--(?:unset|add|replace)/.test(word));
}

function skipsHooks(command: readonly string[]) {
    if (setsSkippingVariable(command)) return true;
    const words = gitWords(command) ?? [];
    for (let index = 0; index < words.length; index++) {
        const word = words[index] ?? '';
        if (!word.startsWith('-')) {
            const rest = words.slice(index + 1);
            return word === 'config' ? changesHooksPath(rest) : skipsWithOption(word, rest);
        }
        const takesValue = GIT_VALUES.has(word);
        const setting = takesValue ? words[index + 1] : word.replace(/^--config-env=/, '');
        if ((word === '-c' || word.startsWith('--config-env')) && setting?.toLowerCase().startsWith(HOOKS_PATH)) return true;
        if (takesValue) index++;
    }
    return false;
}

function commandOf(call: unknown) {
    if (typeof call === 'object' && call !== null && 'tool_input' in call) {
        const { tool_input: input } = call;
        if (typeof input === 'object' && input !== null && 'command' in input && typeof input.command === 'string') return input.command;
    }
    throw new Error('The tool call has no command.');
}

function main() {
    const reader = new ShellReader(commandOf(JSON.parse(readFileSync(0, 'utf8'))));
    reader.read();
    if (!reader.commands.some(skipsHooks)) return;
    console.log(JSON.stringify({ hookSpecificOutput: { hookEventName: 'PreToolUse', permissionDecision: 'deny',
        permissionDecisionReason: 'This command would skip the Git hooks, and no code check may be skipped. Run it without that option, setting or variable, and fix what the hook reports.' } }));
}

main();
