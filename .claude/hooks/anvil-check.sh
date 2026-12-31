#!/bin/sh
# PostToolUse hook for Edit and Write: checks the written file with Anvil, and a C# or TypeScript file also with the project's
# ast-grep and oxlint rules (sgconfig.yml, .oxlintrc.json). It returns only findings. The commit hook runs the same rules on the
# whole tree through the one code check (tools/lint/check.ts).
# Files outside a git checkout, and files git ignores, are not publication inputs and are not checked.
set -u
hooks=$(cd "$(dirname "$0")" && pwd -P)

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

# The rules select files by their path from the root.
path=$(git ls-files --full-name --cached --others --exclude-standard -- "$file" | head -1)
bin="$root/node_modules/.bin"
lint=""
# The lint rules are this project's. All its worktrees share one git directory; another repository has its own.
repository() { git -C "$1" rev-parse --path-format=absolute --git-common-dir; }
[ "$(repository "$root")" = "$(repository "$hooks")" ] || path=""
case "$path" in
_bmad*) ;;
*.cs | *.ts | *.mts | *.cts)
    if [ ! -f sgconfig.yml ]; then
        lint="The lint rules did not run: $root has none. Merge origin/main."
    elif [ ! -x "$bin/ast-grep" ] || [ ! -x "$bin/oxlint" ]; then
        lint="The lint rules did not run: the tools are not installed. Run 'npm ci --ignore-scripts' in $root."
    else
        lint=$("$bin/ast-grep" scan --report-style short "$path" 2>&1) && lint=""
        case "$path" in
        *.ts | *.mts | *.cts) more=$("$bin/oxlint" -f unix "$path" 2>&1) || lint="$lint
$more" ;;
        esac
        more=$(tools/lint/no-suppressions.sh "$path" 2>&1) || lint="$lint
$more"
    fi
    ;;
esac

[ -z "$findings$lint" ] && exit 0
report "The write to $file was made, and these checks found:
$findings
$(printf '%s' "$lint" | grep -v 'postinstall' | head -20)
Fix what this write added before the next step. Leave findings on lines you did not change."
