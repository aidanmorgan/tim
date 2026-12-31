#!/bin/sh
# Fails if a C# or TypeScript file under the given paths, or in the whole tree without any, holds a comment that switches a lint rule off,
# or a TypeScript file a tag that hides an unused export from knip.
# It is a text search, not a lint rule, because such a comment would switch a lint rule off too.
# Build output, installed packages, folders whose name starts with a dot (generated code) and BMAD's files are not project source.
set -u
[ $# -gt 0 ] || set -- .
# The macOS grep reports a missing path as "nothing found" when --include is given.
for path in "$@"; do
    [ -e "$path" ] || { echo "error: $path does not exist, so its lint suppressions were not checked." >&2; exit 2; }
done

result=0
# refuse <error text> <file types for grep> -- <pattern> <paths>
# In the pattern for hidden folders, [!/] keeps the macOS grep from matching the start path itself (./tools).
refuse() {
    text=$1
    shift
    found=$(grep -rnoE --exclude-dir=node_modules --exclude-dir=bin --exclude-dir=obj --exclude-dir=build --exclude-dir=AppBundle \
        --exclude-dir=TestResults --exclude-dir=plans --exclude-dir='.[!/]*' --exclude-dir='_bmad*' "$@")
    case $? in
    0)
        printf '%s\n' "$found"
        echo "error: $text" >&2
        result=1
        ;;
    1) ;;
    *) exit 2 ;;
    esac
}

refuse "a comment must not switch a lint rule off. Fix the code. For a justified exception, name the file in the rule it breaks: 'ignores' in tools/lint/rules/, 'overrides' in .oxlintrc.json." \
    --include='*.cs' --include='*.ts' --include='*.mts' --include='*.cts' -- 'ast-grep-ignore|(oxlint|eslint)-disable' "$@"
# Not a mail address, a longer word, or a package such as @beta/name.
refuse "the tags @public, @beta and @alias hide an unused export from the unused-code check. Remove the tag, and the export if nothing uses it." \
    --include='*.ts' --include='*.mts' --include='*.cts' -- '(^|[^A-Za-z0-9_])@(public|beta|alias)([^A-Za-z0-9_/-]|$)' "$@"
exit $result
