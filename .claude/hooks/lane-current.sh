#!/bin/sh
# PreToolUse hook for Edit and Write: refuses an edit in a lane that does not hold origin/main (the loop protocol's "Lanes stay current").
# A lane is a worktree of this repository under .claude/worktrees with a branch. One with uncommitted work, new files included, may finish
# it: its commit hook may need more edits. A merge in progress, a detached copy and files that git ignores are let through.
# It uses origin/main as the last fetch or push left it, and no network.
# It runs at every edit, and processes are what costs time: in a lane that is current it starts jq and one git.
set -u
# A look must not take the index lock from a commit that is running in the lane.
export GIT_OPTIONAL_LOCKS=0

# Exit 1 shows a hook error and refuses nothing.
file=$(jq -er '.tool_input.file_path' 2>&1) || {
    echo "lane-current.sh did not check this edit. jq said: ${file:-nothing, the input is empty}" >&2
    exit 1
}
case "$file" in
/*) ;;
*) file=$PWD/$file ;;
esac

# The file and its folders may not exist yet. The real path finds a lane behind a linked folder. Not found, because each would cost a
# process: a file that is itself a link into a lane, and a path that spells .claude with capitals.
folder=${file%/*}
while [ ! -d "${folder:-/}" ]; do folder=${folder%/*}; done
new=${file#"$folder"/}
folder=$(cd -P "${folder:-/}" && pwd -P)
case "$folder/" in
*/.claude/worktrees/?*) ;;
*) exit 0 ;;
esac

git -C "$folder" merge-base --is-ancestor refs/remotes/origin/main HEAD 2>/dev/null
behind=$?
[ "$behind" = 0 ] && exit 0

context() {
    jq -n --arg text "$1" '{hookSpecificOutput: {hookEventName: "PreToolUse", additionalContext: $text}}'
    exit 0
}
failed() { context "Git could not tell whether this lane holds origin/main, so the edit was not checked. Run 'git -C \"$folder\" merge-base --is-ancestor origin/main HEAD' to see why."; }

# Another repository, or a folder in none, is not ours to judge, whatever git says there.
ours=$(git -C "${0%/*}" rev-parse --path-format=absolute --git-common-dir 2>/dev/null) || failed
case "$folder" in
"${ours%/.git}"/.claude/worktrees/*) ;;
*) exit 0 ;;
esac
lane=$(git -C "$folder" rev-parse --path-format=absolute --git-common-dir --show-toplevel --git-dir refs/remotes/origin/main --symbolic-full-name HEAD 2>/dev/null) || failed
{ read -r repository; read -r root; read -r state; read -r main; read -r branch; } <<END
$lane
END
[ "$repository" = "$ours" ] || exit 0
if [ "$branch" = HEAD ] || [ -f "$state/MERGE_HEAD" ]; then exit 0; fi
[ "$behind" = 1 ] || failed

git -C "$folder" check-ignore -q -- "$new" 2>/dev/null
case $? in
0) exit 0 ;;
1) ;;
*) failed ;;
esac

short=${main%"${main#?????????}"}
work=$(git -C "$root" status --porcelain 2>/dev/null) || failed
[ -z "$work" ] || context "Main has moved to $short: commit this lane's work as soon as the commit hook takes it, then merge origin/main."

changed=$(git -C "$root" diff --name-only "HEAD...$main" -- AGENTS.md .claude/rules _bmad/custom 2>/dev/null) || failed
names=$(printf '%s' "$changed" | tr '\n' ' ')
jq -n --arg reason "Main has moved to $short and this lane does not hold it. Run 'git merge origin/main' in $root before the next edit. ${names:+Then read the changed rules again: $names.}" \
    '{hookSpecificOutput: {hookEventName: "PreToolUse", permissionDecision: "deny", permissionDecisionReason: $reason}}'
