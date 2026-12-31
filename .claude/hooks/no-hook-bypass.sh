#!/bin/sh
# PreToolUse hook for Bash: refuses a command that would skip the Git hooks (--no-verify, commit -n, core.hooksPath, a skipping variable).
# tools/lint/hook-bypass.ts reads the command. Most commands hold none of these words, and cost no start of Node.
set -u
input=$(cat)
case "$input" in
*git* | *ANVIL_SKIP_HOOKS* | *CSHARP_GATE_STAGED_HOOK*) printf '%s' "$input" | node "$(dirname "$0")/../../tools/lint/hook-bypass.ts" ;;
esac
