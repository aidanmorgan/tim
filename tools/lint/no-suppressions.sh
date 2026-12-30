#!/bin/sh
# Fails if a C# or TypeScript file under the given paths holds a comment that switches a lint rule off.
# It is a text search, not a lint rule, because such a comment would switch a lint rule off too.
# Build output, installed packages and the generated wire bindings are not project source.
set -u
found=$(grep -rnE --include='*.cs' --include='*.ts' --exclude-dir=node_modules --exclude-dir=bin --exclude-dir=obj \
    --exclude-dir=.wire 'ast-grep-ignore|(oxlint|eslint)-disable' "$@")
case $? in
0)
    printf '%s\n' "$found"
    echo "error: a comment must not switch a lint rule off. Fix the code, or name the file as an exception in the rule." >&2
    exit 1
    ;;
1) exit 0 ;;
*) exit 2 ;;
esac
