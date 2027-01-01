// Every rule that a settings file of oxlint names must be in force, in every folder. oxlint says nothing when one is not: a rule whose plugin
// is not in the list is left out, and an override switches a rule off for its files. So this compares the file with what oxlint makes of it.
// tools/lint/lint-canary.sh runs it.
import { execFileSync } from 'node:child_process';
import ts from 'typescript';

const SETTINGS = ['.oxlintrc.json', '.oxlintrc.typed.json'];
/** The limits are for the code. A test may be as long as its scene needs. */
const OFF_IN_TESTS = new Set(['complexity', 'sonarjs/cognitive-complexity']);
const TESTS = '**/*.test.{ts,mts,cts}';

const isGroup = (value: unknown): value is Record<string, unknown> => typeof value === 'object' && value !== null && !Array.isArray(value);
const groupIn = (value: unknown, name: string): Record<string, unknown> => {
    const inner = isGroup(value) ? value[name] : undefined;
    return isGroup(inner) ? inner : {};
};
const listIn = (value: unknown, name: string): unknown[] => {
    const inner = isGroup(value) ? value[name] : undefined;
    return Array.isArray(inner) ? inner : [];
};
/** A rule stands as its level, or as a list of its level and its options. oxlint prints the level error as deny. */
const isOn = (rule: unknown): boolean => ['error', 'deny'].includes(String(Array.isArray(rule) ? rule[0] : rule));

function overrideFindings(settings: string, override: unknown): string[] {
    const files = listIn(override, 'files').join(', ');
    const off = Object.entries(groupIn(override, 'rules')).filter(([rule, level]) => !isOn(level) && !(files === TESTS && OFF_IN_TESTS.has(rule)))
        .map(([rule]) => `${settings} switches ${rule} off for ${files}.`);
    // A list of plugins in an override takes the place of the list of the file.
    return listIn(override, 'plugins').length > 0 ? [...off, `${settings} has other plugins for ${files}.`] : off;
}

function findings(settings: string): string[] {
    const named: unknown = ts.readConfigFile(settings, path => ts.sys.readFile(path)).config;
    const made: unknown = JSON.parse(execFileSync('oxlint', ['-c', settings, '--print-config'], { encoding: 'utf8' }));
    const inForce = groupIn(made, 'rules'), rules = Object.keys(groupIn(named, 'rules'));
    return [
        ...rules.length === 0 ? [`${settings} names no rule.`] : [],
        ...rules.filter(rule => !isOn(inForce[rule.replace(/^eslint\//u, '')]))
            .map(rule => `${settings} names ${rule}, and it is not in force. Is its plugin in the list, and its level "error"?`),
        ...listIn(made, 'overrides').flatMap(override => overrideFindings(settings, override)),
    ];
}

const found = SETTINGS.flatMap(settings => findings(settings));
for (const finding of found) console.error(`error: ${finding}`);
if (found.length > 0) process.exitCode = 1;
