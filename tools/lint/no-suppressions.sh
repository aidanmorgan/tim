#!/bin/sh
# Fails if a C# or TypeScript file under the given paths, or in the whole tree without any, holds a comment that switches a lint rule off.
# It is a text search, not a lint rule, because such a comment would switch a lint rule off too.
# Build output, installed packages, folders whose name starts with a dot (generated code) and BMAD's files are not project source.
set -u
[ $# -gt 0 ] || set -- .
# The macOS grep reports a missing path as "nothing found" when --include is given.
for path in "$@"; do
    [ -e "$path" ] || { echo "error: $path does not exist, so its lint suppressions were not checked." >&2; exit 2; }
done
# In the pattern for hidden folders, [!/] keeps the macOS grep from matching the start path itself (./tools).
found=$(grep -rnE --include='*.cs' --include='*.ts' --include='*.mts' --include='*.cts' --exclude-dir=node_modules --exclude-dir=bin --exclude-dir=obj --exclude-dir=build --exclude-dir=AppBundle --exclude-dir=TestResults --exclude-dir=plans \
    --exclude-dir='.[!/]*' --exclude-dir='_bmad*' 'ast-grep-ignore|(oxlint|eslint)-disable' "$@")
case $? in
0)
    printf '%s\n' "$found"
    echo "error: a comment must not switch a lint rule off. Fix the code. For a justified exception, name the file in the rule it breaks: 'ignores' in tools/lint/rules/, 'overrides' in .oxlintrc.json." >&2
    exit 1
    ;;
1) exit 0 ;;
*) exit 2 ;;
esac
