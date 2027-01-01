#!/bin/sh
# A lint rule that stops running must fail the checks: oxlint says nothing of a rule that its settings no longer name, and its support for
# plugins is in alpha. This plants one function over both complexity limits and one at both, and requires exactly the two reports of the
# first. Then it plants one fault for each rule that needs types, and requires exactly one report of each.
set -eu

canary=$(mktemp -d "${TMPDIR:-/tmp}/lint-canary.XXXXXX")
trap 'rm -rf "$canary"' EXIT

# branches <name> <ifs> <loops>: cyclomatic complexity is 1 + ifs + loops; cognitive complexity is ifs + 1 + 2 + ... + loops.
branches() {
    echo "export function $1(x: number) {"
    echo "    let y = 0;"
    i=0; while [ $i -lt "$2" ]; do i=$((i + 1)); echo "    if (x === $i) y += $i;"; done
    i=0; while [ $i -lt "$3" ]; do i=$((i + 1)); echo "    while (y < x + $i) {"; done
    echo "    y++;"
    i=0; while [ $i -lt "$3" ]; do i=$((i + 1)); echo "    }"; done
    echo "    return y;"
    echo "}"
}
{ branches over 16 4; branches within 15 4; } > "$canary/canary.ts"

# Each rule must be in the report once.
reported_once() {
    for rule in "$@"; do
        if [ "$(printf '%s\n' "$report" | grep -cF "($rule)")" -ne 1 ]; then
            echo "error: $rule must report its planted fault once, and nothing else. The report was:" >&2
            printf '%s\n' "$report" >&2
            exit 1
        fi
    done
}

report=$(oxlint -c .oxlintrc.json -f unix "$canary/canary.ts" 2>&1) || true
reported_once complexity cognitive-complexity

cat > "$canary/typed.ts" << 'END'
enum Kind { One, Two }
enum Other { One }
declare const loose: any;
declare function late(): Promise<void>;
declare function takes(text: string): void;
declare const kind: Kind;
declare const maybe: string | undefined;
export const assigned: string = loose;
export const member = String(loose.name);
loose();
takes(loose);
export function returned(): string { return loose; }
export const asserted = loose as string;
export const compared = kind === Other.One;
export const converted: Kind = 1;
late();
[1].forEach(async () => { await late(); });
export async function awaited() { await maybe; }
export function chosen() { switch (kind) { case Kind.One: return 1; } return 0; }
export const sure = maybe!;
END
echo '{ "compilerOptions": { "strict": true, "target": "es2022", "module": "es2022", "types": [] }, "files": ["typed.ts"] }' > "$canary/tsconfig.json"

report=$(oxlint --type-aware -c .oxlintrc.typed.json -f unix "$canary/typed.ts" 2>&1) || true
reported_once no-unsafe-assignment no-unsafe-member-access no-unsafe-call no-unsafe-argument no-unsafe-return no-unsafe-type-assertion \
    no-unsafe-enum-comparison no-unsafe-enum-assignment no-floating-promises no-misused-promises await-thenable switch-exhaustiveness-check \
    no-non-null-assertion
