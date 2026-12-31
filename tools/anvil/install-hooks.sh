#!/bin/sh
# Installs the hooks of tools/anvil/git-hooks in the hooks folder that all worktrees of this clone share. It overwrites nothing: when
# another hook of one of these names is there, it names that file, installs none and ends with 1.
set -eu
if setting=$(git config --show-scope --get core.hooksPath); then
    scope=${setting%%	*}
    echo "install-hooks: the $scope Git setting core.hooksPath is '${setting#*	}', so Git would not run the installed hooks; nothing was installed." >&2
    echo "The owner removes it with: git config --$scope --unset-all core.hooksPath" >&2
    exit 1
fi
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
