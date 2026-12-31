#!/bin/sh
# Oxlint's support for plugins is in alpha, so a rule that stops running must fail the checks. This plants one function over both
# complexity limits, and one at both, and requires exactly the two reports of the first.
set -eu

canary=$(mktemp -d "${TMPDIR:-/tmp}/complexity-canary.XXXXXX")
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

report=$(oxlint -c .oxlintrc.json -f unix "$canary/canary.ts" 2>&1) || true
for rule in 'eslint(complexity)' 'sonarjs(cognitive-complexity)'; do
    if [ "$(printf '%s\n' "$report" | grep -cF "$rule")" -ne 1 ]; then
        echo "error: $rule must report the planted function over the limit, and only that one. It reported:" >&2
        printf '%s\n' "$report" >&2
        exit 1
    fi
done
