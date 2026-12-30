#!/bin/sh
# PreToolUse hook for Bash: refuses a foreground command that sleeps five seconds or more outside a loop.
set -u

input=$(cat)
[ "$(printf '%s' "$input" | jq -r '.tool_input.run_in_background // false')" = "true" ] && exit 0

command=$(printf '%s' "$input" | jq -r '.tool_input.command // empty')
# A Monitor call reaches this hook as a Bash call, so a loop, which is how a monitor waits, is let through.
printf '%s' "$command" | tr '\n' ';' |
    grep -Eq '(^|[;&|({!]|[[:space:]](then|else|do))[[:space:]]*(while|until|for)[[:space:](].*[;[:space:]]do[;[:space:]]' && exit 0

if printf '%s\n' "$command" |
    grep -Eq '(^|[;&|({!]|[[:space:]](then|else)|(^|[[:space:]])time)[[:space:]]*sleep[[:space:]]+([5-9]|[1-9][0-9]+|[0-9.]+[mhd])'; then
    jq -n '{hookSpecificOutput: {hookEventName: "PreToolUse", permissionDecision: "deny",
        permissionDecisionReason: "Do not wait by sleeping. Start the long command with run_in_background and act on its completion notice, or use Monitor for a condition."}}'
fi
