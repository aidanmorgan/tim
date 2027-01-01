import { CloseFindingScenario } from './runtime/close-finding-scenario.js';
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { readdirSync, readFileSync } from 'node:fs';
import test from 'node:test';

// Blind hunter 13 (Story 9.4b): WorkshopDriver.close() threw from each suite's `finally`, replacing the test's own failure.
// Its findings now go through workshop-close-findings.ts; these fixtures run under a real node:test runner.
function run(scenario: CloseFindingScenario, reporter = 'spec'): { status: number | null; output: string } {
    const { NODE_TEST_CONTEXT: _, ...parentEnvironment } = process.env;
    const env = { ...parentEnvironment, CLOSE_FINDING_SCENARIO: String(scenario) };
    const result = spawnSync(process.execPath, ['--test', `--test-reporter=${reporter}`, new URL('./runtime/close-findings-fixture.js', import.meta.url).pathname], { encoding: 'utf8', env });
    return { status: result.status, output: result.stdout + result.stderr };
}

test('a close finding fails a test that otherwise passed', () => {
    const { status, output } = run(CloseFindingScenario.Finding);
    assert.equal(status, 1);
    assert.match(output, /Session close finding \(after the test\): the browser did not close/u);
});

test("a close finding never replaces the test's own failure, and is still reported", () => {
    const { status, output } = run(CloseFindingScenario.PrimaryFailure);
    assert.equal(status, 1);
    assert.match(output, /the primary failure/u);
    assert.match(output, /Session close finding \(after the test\): the browser did not close/u);
});

test('several findings of one test are aggregated, not dropped', () => {
    const { status, output } = run(CloseFindingScenario.MultipleFindings);
    assert.equal(status, 1);
    assert.match(output, /2 session close findings/u);
    assert.match(output, /first finding/u);
    assert.match(output, /second finding/u);
});

test("a recorded finding with no test to fail still fails the file (catch-all)", () => {
    const { status, output } = run(CloseFindingScenario.UnownedFinding);
    assert.equal(status, 1);
    assert.match(output, /closed after the suite/u);
});

// Murdoch-2 R2-F6: a suite's own `after` hook closes with closeAfterSuite, which fails that suite (nothing is in flight in
// a suite hook to mask), so the finding is reported against the suite, not against workshop-close-findings.ts.
test("a finding raised in a suite's after hook is reported against that suite", () => {
    const { status, output } = run(CloseFindingScenario.SuiteFinding, 'tap');
    assert.equal(status, 1);
    assert.match(output, /^not ok \d+ - the suite$/mu);
    assert.match(output, /closed after the suite/u);
    assert.doesNotMatch(output, /^not ok \d+ - .*workshop-close-findings/mu);
    assert.match(output, /^ {4}ok \d+ - passes$/mu, 'its tests keep their own result');
});
test('closeAfterSuite with no findings passes (control)', () => {
    assert.equal(run(CloseFindingScenario.CleanSuite).status, 0);
});

// The whole class: every Chrome suite that closes its driver in a suite `after` hook uses closeAfterSuite, so no suite-level
// finding can fall through to the file-level catch-all.
// The text of every `after(...)` hook call, by balanced parentheses (any hook form: async or not, braces or an expression).
function afterHooks(source: string): string[] {
    const hooks = [];
    for (const match of source.matchAll(/\bafter\(/gu)) {
        let depth = 0, at = match.index + match[0].length - 1;
        for (; at < source.length; at++) {
            if (source[at] === '(') depth++;
            else if (source[at] === ')' && --depth === 0) break;
        }
        hooks.push(source.slice(match.index, at + 1));
    }
    return hooks;
}
const closesInHook = (source: string): boolean => afterHooks(source).some(hook => hook.includes('.close()'));
test('no Chrome suite closes its driver with close() in a suite after hook', () => {
    const directory = new URL('../../tools/e2e/', import.meta.url);
    const offenders = readdirSync(directory).filter(name => name.endsWith('.test.ts'))
        .filter(name => closesInHook(readFileSync(new URL(name, directory), 'utf8')));
    assert.deepEqual(offenders, []);
    // Controls: every hook form is seen, and closeAfterSuite is not close().
    for (const form of ['after(async () => { await driver?.close(); });', 'after(() => driver.close());',
        'after(async () => { if (driver) { await driver.close(); } });']) {
        assert.equal(closesInHook(form), true, form);
    }
    for (const form of ['after(async () => { await driver.closeAfterSuite(); });', 'after(async () => { await WorkshopDriver.closeAfterSuite(driver); });']) {
        assert.equal(closesInHook(form), false, form);
    }
});

test('a clean close passes (control), and a finding is raised once, not again for later tests', () => {
    assert.equal(run(CloseFindingScenario.CleanTest).status, 0);
    const { output } = run(CloseFindingScenario.FindingOnce);
    assert.equal(output.match(/Session close finding \(after the test\): only once/gu)?.length, 1);
    assert.match(output, /✔ second/u);
});
