#!/bin/sh
# PreToolUse hook for Bash: refuses a foreground command that waits by sleeping five seconds or more.
set -u

input=$(cat)
# The Bash matcher also fires for Monitor, which runs in the background and may sleep between checks.
[ "$(printf '%s' "$input" | jq -r '.tool_name')" = "Monitor" ] && exit 0
[ "$(printf '%s' "$input" | jq -r '.tool_input.run_in_background // false')" = "true" ] && exit 0

if printf '%s' "$input" | jq -r '.tool_input.command // empty' |
    grep -Eq '(^|[;&|(]|[[:space:]](do|then|else))[[:space:]]*sleep[[:space:]]+([5-9]|[1-9][0-9]+|[0-9.]+[mhd])'; then
    jq -n '{hookSpecificOutput: {hookEventName: "PreToolUse", permissionDecision: "deny",
        permissionDecisionReason: "Do not wait by sleeping. Start the long command with run_in_background and act on its completion notice, or use Monitor for a condition."}}'
fi
