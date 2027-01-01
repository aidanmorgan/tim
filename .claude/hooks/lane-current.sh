#!/bin/sh
# PreToolUse hook for Edit and Write: refuses an edit in a lane that does not hold origin/main (the loop protocol's "Lanes stay current").
# A lane is a worktree of this repository under .claude/worktrees with a branch. One with uncommitted work may finish it: its commit hook
# may need more edits. A merge in progress, a detached review copy and ignored files are let through.
# It uses origin/main as the last fetch or push left it, and no network.
set -u
# A look must not take the index lock from a commit that is running in the lane.
export GIT_OPTIONAL_LOCKS=0

file=$(jq -r '.tool_input.file_path // empty')
case "$file" in
/*/.claude/worktrees/*) ;;
*) exit 0 ;;
esac

# The file and its folders may not exist yet.
folder=${file%/*}
while [ ! -d "${folder:-/}" ]; do folder=${folder%/*}; done
folder=${folder:-/}

context() {
    jq -n --arg text "$1" '{hookSpecificOutput: {hookEventName: "PreToolUse", additionalContext: $text}}'
    exit 0
}
failed() { context "Git could not tell whether this lane holds origin/main, so the edit was not checked. Run 'git -C \"$folder\" status' and 'git -C \"$folder\" rev-parse origin/main' to see why."; }
repository() { git -C "$1" rev-parse --path-format=absolute --git-common-dir 2>/dev/null; }

lane=$(git -C "$folder" rev-parse --path-format=absolute --show-toplevel --git-dir refs/remotes/origin/main --symbolic-full-name HEAD 2>/dev/null) || failed
{ read -r root; read -r state; read -r main; read -r branch; } <<END
$lane
END
case "$root" in
*/.claude/worktrees/*) ;;
*) exit 0 ;;
esac
[ "$branch" = HEAD ] || [ -f "$state/MERGE_HEAD" ] && exit 0

git -C "$root" merge-base --is-ancestor "$main" HEAD 2>/dev/null
case $? in
0) exit 0 ;;
1) ;;
*) failed ;;
esac

[ "$(repository "$root")" = "$(repository "$(dirname "$0")")" ] || exit 0
git -C "$folder" check-ignore -q -- "${file#"$folder"/}" 2>/dev/null
case $? in
0) exit 0 ;;
1) ;;
*) failed ;;
esac

short=$(git -C "$root" rev-parse --short "$main") || failed
work=$(git -C "$root" status --porcelain --untracked-files=no 2>/dev/null) || failed
[ -z "$work" ] || context "Main has moved to $short: commit this lane's work as soon as the commit hook takes it, then merge origin/main."

changed=$(git -C "$root" diff --name-only "HEAD...$main" -- AGENTS.md .claude/rules _bmad/custom .claude/skills 2>/dev/null) || failed
# A skill is named by its folder, so that an update of many skills does not hide the rest.
names=$(printf '%s\n' "$changed" | sed 's#^\(\.claude/skills/[^/]*\)/.*#\1#' | uniq | paste -s -d ' ' -)
jq -n --arg reason "Main has moved to $short and this lane does not hold it. Run 'git merge origin/main' in $root before the next edit. ${names:+Then read the changed rules again: $names.}" \
    '{hookSpecificOutput: {hookEventName: "PreToolUse", permissionDecision: "deny", permissionDecisionReason: $reason}}'
