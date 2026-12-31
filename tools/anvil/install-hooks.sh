#!/bin/sh
# Installs the hooks of tools/anvil/git-hooks in the hooks folder that all worktrees of this clone share. It overwrites nothing: when
# another hook of one of these names is there, it names that file, installs none and ends with 1.
set -eu
source=$(cd "$(dirname "$0")/git-hooks" && pwd -P)
hooks="$(git rev-parse --path-format=absolute --git-common-dir)/hooks"
for hook in "$source"/*; do
    installed="$hooks/$(basename "$hook")"
    if [ -e "$installed" ] && ! cmp -s "$hook" "$installed"; then
        echo "install-hooks: another hook is already at $installed; nothing was installed" >&2
        exit 1
    fi
done
mkdir -p "$hooks"
for hook in "$source"/*; do
    installed="$hooks/$(basename "$hook")"
    [ -e "$installed" ] || cp "$hook" "$installed"
    chmod +x "$installed"
done
echo "install-hooks: the hooks are in $hooks"
