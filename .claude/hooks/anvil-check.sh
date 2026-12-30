#!/bin/sh
# PostToolUse hook for Edit and Write: checks the written file with Anvil and returns only findings.
# Files outside a git checkout, and files git ignores, are not publication inputs and are not checked.
set -u

file=$(jq -r '.tool_input.file_path // empty')
[ -n "$file" ] && [ -f "$file" ] || exit 0

root=$(git -C "$(dirname "$file")" rev-parse --show-toplevel 2>/dev/null) || exit 0
git -C "$root" check-ignore -q "$file" && exit 0

report() {
    jq -n --arg reason "$1" '{decision: "block", reason: $reason}'
    exit 0
}

cd "$root" || exit 0
result=$(anvil check --json --no-tui "$file" 2>/dev/null)
if ! printf '%s' "$result" | jq -e 'has("summary")' >/dev/null 2>&1; then
    report "Anvil could not check $file. The write was made; run 'anvil check \"$file\"' to see why."
fi

findings=$(printf '%s' "$result" | jq -r '.warnings[] | "- \(.severity // "warning") line \(.line // "?"): \(.title // .category // "finding"): \(.message // .)"' | head -20)
[ -z "$findings" ] && exit 0
report "The write to $file was made, and Anvil found:
$findings
Fix what this write added before the next step. Leave findings on lines you did not change."
